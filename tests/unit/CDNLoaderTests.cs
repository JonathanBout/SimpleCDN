using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using SimpleCDN.Services;
using SimpleCDN.Services.Caching.Implementations;
using SimpleCDN.Services.Implementations;
using SimpleCDN.Tests.Mocks;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using static SimpleCDN.Services.Implementations.IndexGenerator;

namespace SimpleCDN.Tests.Unit
{
	[TestFixture]
	public class CDNLoaderTests
	{
		const string JSON_FILENAME = "file.json";
		const string TEXT_FILENAME = "data/file.txt";
		const string SVG_FILENAME = "data/image.svg";
		const string PNG_FILENAME = "data/image.png";
		const string DEEPLY_NESED_FILENAME = "data/nested/deeply/nested/file.txt";
		const string INACCESSIBLE_FILENAME = "../inaccesible.txt";
		const string DOTFILE_FILENAME = ".gitignore";

		const string DOTDIRECTORY_WITH_FILE_FILENAME = ".directory/file.txt";

		const string JSON_CONTENT = "{}";
		const string TEXT_CONTENT = "Hello, world!";
		const string SVG_CONTENT = "<svg></svg>";

		private static readonly Dictionary<string, MockFile> Files = new()
		{
			["/" + JSON_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes(JSON_CONTENT)),
			["/" + TEXT_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes(TEXT_CONTENT)),
			["/" + SVG_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes(SVG_CONTENT)),
			["/" + PNG_FILENAME] = new(DateTime.Now, new byte[200]),
			["/" + DEEPLY_NESED_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes(TEXT_CONTENT)),
			["/" + INACCESSIBLE_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes(":(")),
			["/" + DOTFILE_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes("[Bb]in/")),
			["/" + DOTDIRECTORY_WITH_FILE_FILENAME] = new(DateTime.Now, Encoding.UTF8.GetBytes("Hello, world!")),
		};

		private static CDNLoader CreateLoader(Action<CDNConfiguration>? configure = null)
		{
			var options = new OptionsMock<CDNConfiguration>(new() { DataRoot = "/" });

			if (configure is not null)
			{
				configure(options.CurrentValue);
			}

			var fileReader = new MockFileReader(Files);

			return new CDNLoader(
				options,
				new MockIndexGenerator(),
				new MockCacheManager(),
				new MockLogger<CDNLoader>(),
				fileReader,
				fileReader,
				new MockCompressor());
		}

		private static (CDNLoader loader, MockFileReader fileReader, MockIndexGenerator indexGenerator) CreateCachingLoader(Action<CDNConfiguration>? configure = null)
		{
			var options = new OptionsMock<CDNConfiguration>(new() { DataRoot = "/" });
			configure?.Invoke(options.CurrentValue);

			var fileReader = new MockFileReader(Files);
			var indexGenerator = new MockIndexGenerator();
			var cacheManager = new CacheManager(new DistributedCacheMock(), new OptionsMock<CacheConfiguration>(new()), new MockLogger<CacheManager>());

			var loader = new CDNLoader(options, indexGenerator, cacheManager, new MockLogger<CDNLoader>(), fileReader, fileReader, new MockCompressor());
			return (loader, fileReader, indexGenerator);
		}

		private static (CDNLoader loader, CountingCompressionManager compressor, MockFileReader fileReader) CreateCompressingLoader()
		{
			var options = new OptionsMock<CDNConfiguration>(new() { DataRoot = "/" });
			var fileReader = new MockFileReader(Files);
			var cacheManager = new CacheManager(new DistributedCacheMock(), new OptionsMock<CacheConfiguration>(new()), new MockLogger<CacheManager>());
			var compressor = new CountingCompressionManager();

			var loader = new CDNLoader(options, new MockIndexGenerator(), cacheManager, new MockLogger<CDNLoader>(), fileReader, fileReader, compressor);
			return (loader, compressor, fileReader);
		}

		[Test]
		public void Test_CompressedVariant_IsCompressedOnce()
		{
			(CDNLoader loader, CountingCompressionManager compressor, MockFileReader fileReader) = CreateCompressingLoader();

			CDNFile? first = loader.GetFile(TEXT_FILENAME, CompressionAlgorithm.GZip);
			CDNFile? second = loader.GetFile(TEXT_FILENAME, CompressionAlgorithm.GZip);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(first?.Compression, Is.EqualTo(CompressionAlgorithm.GZip));
				Assert.That(second?.Compression, Is.EqualTo(CompressionAlgorithm.GZip));
				Assert.That(second!.Content, Has.Length.EqualTo(TEXT_CONTENT.Length / 2));
				Assert.That(compressor.CompressCalls, Is.EqualTo(1));
				Assert.That(fileReader.LoadIntoArrayCalls, Is.EqualTo(1));
			}
		}

		[Test]
		public void Test_EachEncoding_IsCachedSeparately()
		{
			(CDNLoader loader, CountingCompressionManager compressor, MockFileReader fileReader) = CreateCompressingLoader();

			CDNFile? gzip = loader.GetFile(TEXT_FILENAME, CompressionAlgorithm.GZip);
			CDNFile? brotli = loader.GetFile(TEXT_FILENAME, CompressionAlgorithm.Brotli);
			CDNFile? identity = loader.GetFile(TEXT_FILENAME);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(gzip?.Compression, Is.EqualTo(CompressionAlgorithm.GZip));
				Assert.That(brotli?.Compression, Is.EqualTo(CompressionAlgorithm.Brotli));
				Assert.That(identity?.Compression, Is.EqualTo(CompressionAlgorithm.None));
				Assert.That(Encoding.UTF8.GetString(identity!.Content), Is.EqualTo(TEXT_CONTENT));
				Assert.That(compressor.CompressCalls, Is.EqualTo(2));
				// the uncompressed content is cached too, so the file is read only once
				Assert.That(fileReader.LoadIntoArrayCalls, Is.EqualTo(1));
			}
		}

		[Test]
		public void Test_IncompressibleType_IsNotCompressed()
		{
			(CDNLoader loader, CountingCompressionManager compressor, _) = CreateCompressingLoader();

			CDNFile? file = loader.GetFile(PNG_FILENAME, CompressionAlgorithm.Brotli);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(file?.Compression, Is.EqualTo(CompressionAlgorithm.None));
				Assert.That(compressor.CompressCalls, Is.Zero);
			}
		}

		[Test]
		public void Test_UnchangedFile_IsServedFromCache()
		{
			(CDNLoader loader, MockFileReader fileReader, _) = CreateCachingLoader();

			CDNFile? first = loader.GetFile(TEXT_FILENAME);
			CDNFile? second = loader.GetFile(TEXT_FILENAME);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(second, Is.Not.Null);
				Assert.That(Encoding.UTF8.GetString(second!.Content), Is.EqualTo(TEXT_CONTENT));
				Assert.That(first?.LastModified, Is.EqualTo(second.LastModified));
				// the second request must not touch the disk again
				Assert.That(fileReader.LoadIntoArrayCalls, Is.EqualTo(1));
			}
		}

		[Test]
		public void Test_CacheHits_ShareTheCachedBuffer()
		{
			// the in-memory cache, unlike the mock, hands out its stored buffer itself
			var options = new OptionsMock<CDNConfiguration>(new() { DataRoot = "/" });
			var fileReader = new MockFileReader(Files);
			var cacheOptions = new OptionsMock<CacheConfiguration>(new());
			var inMemoryCache = new InMemoryCache(new OptionsMock<InMemoryCacheConfiguration>(new()), cacheOptions, new MockLogger<InMemoryCache>());
			var cacheManager = new CacheManager(new CacheImplementationResolver(inMemoryCache), cacheOptions, new MockLogger<CacheManager>());
			var loader = new CDNLoader(options, new MockIndexGenerator(), cacheManager, new MockLogger<CDNLoader>(), fileReader, fileReader, new MockCompressor());

			loader.GetFile(TEXT_FILENAME); // fills the cache
			CDNFile? first = loader.GetFile(TEXT_FILENAME);
			CDNFile? second = loader.GetFile(TEXT_FILENAME);

			Assert.That(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(first!.ContentMemory, out ArraySegment<byte> firstSegment), Is.True);
			Assert.That(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(second!.ContentMemory, out ArraySegment<byte> secondSegment), Is.True);

			using (Assert.EnterMultipleScope())
			{
				// no per-request copy: both responses point into the same cache entry
				Assert.That(secondSegment.Array, Is.SameAs(firstSegment.Array));
				Assert.That(Encoding.UTF8.GetString(second.ContentMemory.Span), Is.EqualTo(TEXT_CONTENT));
			}
		}

		[Test]
		public void Test_UnchangedIndex_IsServedFromCache()
		{
			(CDNLoader loader, _, MockIndexGenerator indexGenerator) = CreateCachingLoader();

			loader.GetFile("data/");
			loader.GetFile("data/");

			Assert.That(indexGenerator.GenerateIndexCalls, Is.EqualTo(1));
		}

		[Test]
		public void Test_UnchangedJsonIndex_IsServedFromCache()
		{
			(CDNLoader loader, _, MockIndexGenerator indexGenerator) = CreateCachingLoader(config => config.GenerateIndexJson = true);

			CDNFile? first = loader.GetFile("data/index.json");
			CDNFile? second = loader.GetFile("data/index.json");

			using (Assert.EnterMultipleScope())
			{
				Assert.That(first, Is.Not.Null);
				Assert.That(second?.Content, Is.EqualTo(first!.Content));
				Assert.That(indexGenerator.GenerateIndexJsonCalls, Is.EqualTo(1));
			}
		}

		[TestCase("../inaccesible.txt")]
		[TestCase("/../inaccesible.txt")]
		[TestCase("/../../inaccesible.txt")]
		[TestCase("../../inaccesible.txt")]
		[TestCase("/data/../../inaccesible.txt")]
		public void Test_ParentDirectory_IsInaccesible(string path)
		{
			CDNLoader loader = CreateLoader();

			Assert.That(loader.GetFile(path), Is.Null);
		}

		[TestCase("/nx.txt")]
		[TestCase("nx.txt")]
		[TestCase("/data/nx.txt")]
		[TestCase("/data/nx/nx.txt")]
		public void Test_NonExistentFile_IsInaccesible(string name)
		{
			CDNLoader loader = CreateLoader();
			Assert.That(loader.GetFile(name), Is.Null);
		}

		[TestCase(JSON_FILENAME, JSON_CONTENT, "application/json")]
		[TestCase(TEXT_FILENAME, TEXT_CONTENT, "text/plain")]
		[TestCase(SVG_FILENAME, SVG_CONTENT, "image/svg+xml")]
		[TestCase("/" + JSON_FILENAME, JSON_CONTENT, "application/json")]
		[TestCase("/" + TEXT_FILENAME, TEXT_CONTENT, "text/plain")]
		[TestCase("/" + SVG_FILENAME, SVG_CONTENT, "image/svg+xml")]
		[TestCase("/../" + SVG_FILENAME, SVG_CONTENT, "image/svg+xml")]
		[TestCase("/non-existent/../" + SVG_FILENAME, SVG_CONTENT, "image/svg+xml")]
		public void Test_AccessibleFiles(string name, string content, string mediaType)
		{
			CDNLoader loader = CreateLoader();
			CDNFile? file = loader.GetFile(name);
			Assert.That(file, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(file!.Content, Is.Not.Null);
				Assert.That(Encoding.UTF8.GetString(file.Content), Is.EqualTo(content));
				Assert.That(file.MediaType, Is.EqualTo(mediaType));
			}
		}
	}
}
