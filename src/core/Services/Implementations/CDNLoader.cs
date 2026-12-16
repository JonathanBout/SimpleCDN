using Microsoft.Extensions.Options;
using SimpleCDN.Cache;
using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using SimpleCDN.Services.Caching;
using SimpleCDN.Services.Compression;
using System.Diagnostics.CodeAnalysis;

namespace SimpleCDN.Services.Implementations
{
	internal class CDNLoader(
		IOptionsMonitor<CDNConfiguration> options,
		IIndexGenerator generator,
		ICacheManager cache,
		ILogger<CDNLoader> logger,
		IPhysicalFileReader fs,
		ISystemFileReader systemFiles,
		ICompressionManager compressionManager) : ICDNLoader
	{
		/// <summary>
		/// Separates a path from the encoding in the cache key of a compressed variant.
		/// A NUL character can't occur in a request path, so variant keys never collide with file keys.
		/// </summary>
		private const char VariantKeySeparator = '\0';

		private readonly IIndexGenerator _indexGenerator = generator;
		private readonly IPhysicalFileReader _fs = fs;
		private readonly ISystemFileReader _systemFiles = systemFiles;
		private readonly ICacheManager _cache = cache;
		private readonly ILogger<CDNLoader> _logger = logger;
		private readonly ICompressionManager _compressionManager = compressionManager;

		private readonly IOptionsMonitor<CDNConfiguration> _options = options;

		/// <inheritdoc/>
		/// <remarks>
		/// The file is returned compressed with the most preferred of <paramref name="acceptedCompression"/> when that
		/// is worthwhile for its type and size. Compressed variants are cached, so each one is only produced once.
		/// </remarks>
		public CDNFile? GetFile(string path, params IEnumerable<CompressionAlgorithm> acceptedCompression)
		{
			// normalize the path to remove any leading or trailing slashes
			var pathChars = path.ToCharArray();
			Span<char> pathSpan = pathChars.AsSpan();

			pathSpan.Normalize();

			// if the pathSpan starts with the system files root, we want to serve a system file
			// if there are additional characters after the system files root, the first one must be a '/'
			// as it could be /_cdnthings which wouldn't contain system files but rather user files

			if (pathSpan.StartsWith(GlobalConstants.SystemFilesRelativePath)
				&& (pathSpan.Length == GlobalConstants.SystemFilesRelativePath.Length
					|| pathSpan[GlobalConstants.SystemFilesRelativePath.Length] == '/'))
			{
				return _systemFiles.GetSystemFile(pathSpan[GlobalConstants.SystemFilesRelativePath.Length..], acceptedCompression);
			}

			CompressionAlgorithm encoding = CompressionAlgorithm.MostPreferred(PerformancePreference.None, acceptedCompression);

			var filesystemPath = Path.Join(_options.CurrentValue.DataRoot.AsSpan(), pathSpan);

			if (!IsWithinDataRoot(_options.CurrentValue.DataRoot, filesystemPath))
			{
				// Normalize() already removes ".." segments; this is a second line of defense
				// in case a path still resolves to somewhere outside the data root
				if (_logger.IsEnabled(LogLevel.Warning))
					_logger.LogWarning("Denying access to '{path}', which resolves to outside the data root.", path.ForLog());
				return null;
			}

			if (!_options.CurrentValue.AllowDotFileAccess && _fs.IsDotFile(filesystemPath))
			{
				if (_logger.IsEnabled(LogLevel.Debug))
					_logger.LogDebug("Denying access to dotfile or directory '{dotfile}'.", filesystemPath.ForLog());
				return null;
			}

			// if the path is not a file, we attempt to serve an index file
			if (!_fs.FileExists(filesystemPath))
			{
				if (_options.CurrentValue.GenerateIndexJson && (pathSpan.EndsWith("/index.json") || pathSpan.SequenceEqual("index.json")))
				{
					filesystemPath = Path.GetDirectoryName(filesystemPath);
					if (filesystemPath is null) return null;
					return GetJsonIndexFile(filesystemPath, pathSpan, encoding);
				}
				return GetIndexFile(filesystemPath, pathSpan, encoding);
			}

			return GetRegularFile(filesystemPath, pathSpan, encoding);
		}

		/// <summary>
		/// Checks that <paramref name="filesystemPath"/>, once fully resolved, is the data root or lies inside it.
		/// </summary>
		internal static bool IsWithinDataRoot(string dataRoot, string filesystemPath)
		{
			string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
			string full = Path.GetFullPath(filesystemPath);

			StringComparison comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
				? StringComparison.OrdinalIgnoreCase
				: StringComparison.Ordinal;

			if (!full.StartsWith(root, comparison))
				return false;

			// "/data" must not match "/data-other", and a root of "/" (or "C:\") already ends with a separator
			return full.Length == root.Length
				|| Path.EndsInDirectorySeparator(root)
				|| full[root.Length] == Path.DirectorySeparatorChar
				|| full[root.Length] == Path.AltDirectorySeparatorChar;
		}

		private CDNFile? GetJsonIndexFile(string absolutePath, ReadOnlySpan<char> requestPath, CompressionAlgorithm encoding)
		{
			var requestPathString = requestPath.ToString();
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);

			return Serve(requestPathString, lastModified, MimeType.JSON, encoding,
				() => _indexGenerator.GenerateIndexJson(absolutePath, requestPathString));
		}

		/// <summary>
		/// Gets an index file from the CDN. Index files are generated for directories that don't contain an index.html file.
		/// </summary>
		private CDNFile? GetIndexFile(string absolutePath, ReadOnlySpan<char> requestPath, CompressionAlgorithm encoding)
		{
			if (!_fs.DirectoryExists(absolutePath))
				return null;

			if (!requestPath.EndsWith(['/']))
			{
				// require trailing slash for directories
				return new RedirectCDNFile($"{requestPath}/", true);
			}

			var absoluteIndexHtml = Path.Join(absolutePath, "index.html");

			if (_fs.FileExists(absoluteIndexHtml))
				return GetRegularFile(absoluteIndexHtml, Path.Join(requestPath, "index.html"), encoding);

			var requestPathString = requestPath.ToString();
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);

			return Serve(requestPathString, lastModified, MimeType.HTML, encoding,
				() => _indexGenerator.GenerateIndex(absolutePath, requestPathString));
		}

		/// <summary>
		/// Gets a regular content file from the CDN.
		/// </summary>
		private CDNFile? GetRegularFile(string absolutePath, ReadOnlySpan<char> requestPath, CompressionAlgorithm encoding)
		{
			// callers have already checked that the file exists
			var requestPathString = requestPath.ToString();

			long size = _fs.GetSize(absolutePath);
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);
			MimeType mediaType = MimeTypeHelpers.MimeTypeFromFileName(requestPathString);

			if (!_cache.CanCache(size))
			{
				if (_logger.IsEnabled(LogLevel.Debug))
					_logger.LogDebug("File '{path}' is too big to load into memory, streaming instead", requestPath.ForLog());
				return new BigCDNFile(absolutePath, mediaType.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
			}

			// LoadIntoArray returns null when the file disappeared or could not be read;
			// Serve then returns null instead of serving (or caching) an empty response
			return Serve(requestPathString, lastModified, mediaType, encoding, () => _fs.LoadIntoArray(absolutePath));
		}

		/// <summary>
		/// Serves the content for <paramref name="cacheKey"/> in the requested <paramref name="encoding"/> when that is
		/// worthwhile, using cached copies that are at least as new as <paramref name="lastModified"/>.
		/// </summary>
		/// <param name="cacheKey">The cache key of the uncompressed content.</param>
		/// <param name="lastModified">The modification time of the source. Cached copies created from an older source are ignored.</param>
		/// <param name="mimeType">The type of the content.</param>
		/// <param name="encoding">The encoding the client prefers, or <see cref="CompressionAlgorithm.None"/>.</param>
		/// <param name="produce">Produces the uncompressed content when it isn't cached. May return <see langword="null"/> if it doesn't exist.</param>
		private CDNFile? Serve(string cacheKey, DateTimeOffset lastModified, MimeType mimeType, CompressionAlgorithm encoding, Func<byte[]?> produce)
		{
			bool compress = encoding != CompressionAlgorithm.None && MimeTypeHelpers.IsCompressible(mimeType);
			string variantKey = cacheKey + VariantKeySeparator + encoding.HttpName;

			// 1. the compressed variant, if we made it before
			if (compress && TryGetFresh(variantKey, lastModified, out CachedFile? variant) && variant.Compression == encoding)
			{
				return new CDNFile(variant.ContentMemory, mimeType.ToContentTypeString(), variant.LastModified, variant.Compression);
			}

			// 2. the uncompressed content, from the cache or from its source.
			// A cache hit refers to the cached buffer itself (no copy), so it must never be changed.
			ReadOnlyMemory<byte> content;
			if (TryGetFresh(cacheKey, lastModified, out CachedFile? cached) && cached.Compression == CompressionAlgorithm.None)
			{
				content = cached.ContentMemory;
			} else if (produce() is byte[] produced)
			{
				content = produced;
				_cache.CacheFile(cacheKey, produced, produced.Length, lastModified, mimeType, CompressionAlgorithm.None);
			} else
			{
				return null;
			}

			// 3. compress it once, and keep the result for the next request
			if (compress && TryCompress(encoding, content, out byte[]? compressed))
			{
				_cache.CacheFile(variantKey, compressed, content.Length, lastModified, mimeType, encoding);
				return new CDNFile(compressed, mimeType.ToContentTypeString(), lastModified, encoding);
			}

			return new CDNFile(content, mimeType.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
		}

		private bool TryGetFresh(string key, DateTimeOffset lastModified, [NotNullWhen(true)] out CachedFile? file)
		{
			// a cached copy carries the modification time of the source it was created from,
			// so an equal (or newer) time means it is still fresh
			return _cache.TryGetValue(key, out file) && file.LastModified >= lastModified;
		}

		private bool TryCompress(CompressionAlgorithm encoding, ReadOnlyMemory<byte> content, [NotNullWhen(true)] out byte[]? compressed)
		{
			// the compression manager compresses in-place, and the content may be shared (for example with the cache),
			// so compress a copy
			byte[] copy = content.ToArray();

			if (_compressionManager.Compress(encoding, copy, out int newLength))
			{
				compressed = copy[..newLength];
				return true;
			}

			compressed = null;
			return false;
		}
	}
}
