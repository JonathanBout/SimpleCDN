using Microsoft.Extensions.Options;
using SimpleCDN.Cache;
using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using SimpleCDN.Services.Caching;
using System.Net.Mime;

namespace SimpleCDN.Services.Implementations
{
	internal class CDNLoader(
		IOptionsMonitor<CDNConfiguration> options,
		IIndexGenerator generator,
		ICacheManager cache,
		ILogger<CDNLoader> logger,
		IPhysicalFileReader fs,
		ISystemFileReader systemFiles) : ICDNLoader
	{
		private readonly IIndexGenerator _indexGenerator = generator;
		private readonly IPhysicalFileReader _fs = fs;
		private readonly ISystemFileReader _systemFiles = systemFiles;
		private readonly ICacheManager _cache = cache;
		private readonly ILogger<CDNLoader> _logger = logger;

		private readonly IOptionsMonitor<CDNConfiguration> _options = options;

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
				return GetSystemFile(pathSpan[GlobalConstants.SystemFilesRelativePath.Length..], acceptedCompression);
			}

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
					return GetJsonIndexFile(filesystemPath, pathSpan);
				}
				return GetIndexFile(filesystemPath, pathSpan);
			}

			return GetRegularFile(filesystemPath, pathSpan);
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

		private CDNFile? GetJsonIndexFile(string absolutePath, ReadOnlySpan<char> requestPath)
		{
			var requestPathString = requestPath.ToString();
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);

			if (_cache.TryGetValue(requestPathString, out CachedFile? cachedFile) && cachedFile.LastModified >= lastModified)
				return new CDNFile(cachedFile.Content, MediaTypeNames.Application.Json, cachedFile.LastModified, cachedFile.Compression);

			var index = _indexGenerator.GenerateIndexJson(absolutePath, requestPathString);

			if (index is null)
			{
				return null;
			}

			_cache.CacheFile(requestPathString, index, index.Length, lastModified, MimeType.JSON, CompressionAlgorithm.None);

			return new CDNFile(index, MimeType.JSON.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
		}

		/// <summary>
		/// Gets a system file from the CDN. System files are files that are part of the CDN itself, such as icons or stylesheets.
		/// </summary>
		/// <param name="requestPath">The path of the file to load, relative to the CDN root.</param>
		/// <param name="acceptedAlgorithms">Compression algorithms the client accepts.</param>
		private CDNFile? GetSystemFile(ReadOnlySpan<char> requestPath, params IEnumerable<CompressionAlgorithm> acceptedAlgorithms)
		{
			return _systemFiles.GetSystemFile(requestPath, acceptedAlgorithms);
		}

		/// <summary>
		/// Gets an index file from the CDN. Index files are generated for directories that don't contain an index.html file.
		/// </summary>
		private CDNFile? GetIndexFile(string absolutePath, ReadOnlySpan<char> requestPath)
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
				return GetRegularFile(absoluteIndexHtml, Path.Join(requestPath, "index.html"));

			var requestPathString = requestPath.ToString();
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);

			// the cached entry carries the modification time it was created from, so an equal time means it is still fresh
			if (_cache.TryGetValue(requestPathString, out CachedFile? cachedFile) && cachedFile.LastModified >= lastModified)
				return new CDNFile(cachedFile.Content, cachedFile.MimeType.ToContentTypeString(), cachedFile.LastModified, cachedFile.Compression);

			var index = _indexGenerator.GenerateIndex(absolutePath, requestPathString);

			if (index is null)
				return null;

			_cache.CacheFile(requestPathString, index, index.Length, lastModified, MimeType.HTML, CompressionAlgorithm.None);

			return new CDNFile(index, MimeType.HTML.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
		}

		/// <summary>
		/// Gets a regular content file from the CDN.
		/// </summary>
		private CDNFile? GetRegularFile(string absolutePath, ReadOnlySpan<char> requestPath)
		{
			if (!_fs.FileExists(absolutePath))
				return null;

			var requestPathString = requestPath.ToString();

			long size = _fs.GetSize(absolutePath);
			DateTimeOffset lastModified = _fs.GetLastModified(absolutePath);

			bool canLoadIntoArray = _cache.CanCache(size);

			// the cached entry carries the modification time it was created from, so an equal time means it is still fresh
			if (canLoadIntoArray
				&& _cache.TryGetValue(requestPathString, out CachedFile? cachedFile)
				&& cachedFile.LastModified >= lastModified)
			{
				return new CDNFile(cachedFile.Content, cachedFile.MimeType.ToContentTypeString(), cachedFile.LastModified, cachedFile.Compression);
			}

			MimeType mediaType = MimeTypeHelpers.MimeTypeFromFileName(requestPathString);

			if (!canLoadIntoArray)
			{
				if (_logger.IsEnabled(LogLevel.Debug))
					_logger.LogDebug("File '{path}' is too big to load into memory, streaming instead", requestPath.ForLog());
				return new BigCDNFile(absolutePath, mediaType.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
			}

			if (_fs.LoadIntoArray(absolutePath) is not byte[] content)
			{
				// the file disappeared or could not be read; don't serve (or cache) an empty response
				return null;
			}

			_cache.CacheFile(requestPathString, content, content.Length, lastModified, mediaType, CompressionAlgorithm.None);

			return new CDNFile(content, mediaType.ToContentTypeString(), lastModified, CompressionAlgorithm.None);
		}
	}
}
