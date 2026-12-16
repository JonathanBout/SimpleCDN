using BenchmarkDotNet.Attributes;
using SimpleCDN.Configuration;
using SimpleCDN.Services;
using SimpleCDN.Services.Caching.Implementations;
using SimpleCDN.Services.Compression.Implementations;
using SimpleCDN.Services.Implementations;
using SimpleCDN.Tests.Mocks;

namespace SimpleCDN.Benchmarks
{
	/// <summary>
	/// Measures serving a file that is already in the in-memory cache: the path every repeated request takes.
	/// </summary>
	[MemoryDiagnoser]
	public class CacheHitBenchmarks
	{
		private CDNLoader _loader = null!;

		public static string[] Files { get; } = ["small.css", "large.js"];

		[GlobalSetup]
		public void Setup()
		{
			var files = new Dictionary<string, MockFile>
			{
				["/small.css"] = new(DateTimeOffset.UnixEpoch, new byte[2_000]),
				["/large.js"] = new(DateTimeOffset.UnixEpoch, new byte[600_000]),
			};

			var fileReader = new MockFileReader(files);
			var cacheOptions = new OptionsMock<CacheConfiguration>(new());
			var cache = new InMemoryCache(new OptionsMock<InMemoryCacheConfiguration>(new()), cacheOptions, new MockLogger<InMemoryCache>());
			var cacheManager = new CacheManager(new CacheImplementationResolver(cache), cacheOptions, new MockLogger<CacheManager>());

			_loader = new CDNLoader(
				new OptionsMock<CDNConfiguration>(new() { DataRoot = "/" }),
				new MockIndexGenerator(),
				cacheManager,
				new MockLogger<CDNLoader>(),
				fileReader,
				fileReader,
				new CompressionManager([new GZipCompressor()]));

			// fill the cache
			foreach (var file in Files)
			{
				_loader.GetFile(file);
			}
		}

		[Benchmark]
		[ArgumentsSource(nameof(Files))]
		public CDNFile? GetCachedFile(string file) => _loader.GetFile(file);
	}
}
