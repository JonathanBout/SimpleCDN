using Microsoft.Extensions.Caching.Distributed;
using SimpleCDN.Configuration;
using SimpleCDN.Services.Caching.Implementations;
using SimpleCDN.Tests.Mocks;
using System.Text;

namespace SimpleCDN.Tests.Unit
{
	public class InMemoryCacheTests
	{
		private static InMemoryCache CreateCache(Action<InMemoryCacheConfiguration>? configure = null, Action<CacheConfiguration>? configureCache = null)
		{
			var options = new InMemoryCacheConfiguration();
			var cacheOptions = new CacheConfiguration();

			configure?.Invoke(options);
			configureCache?.Invoke(cacheOptions);

			var optionsMock = new OptionsMock<InMemoryCacheConfiguration>(options);
			var cacheOptionsMock = new OptionsMock<CacheConfiguration>(cacheOptions);

			return new InMemoryCache(optionsMock, cacheOptionsMock, new MockLogger<InMemoryCache>());
		}

		[Test]
		public void Test_UnaddedFile_Misses()
		{
			InMemoryCache cache = CreateCache();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(cache.Count, Is.Zero);
				Assert.That(cache.Size, Is.Zero);
				Assert.That(cache.Keys, Is.Empty);
			}
			Assert.That(cache.Get("/hello.txt"), Is.Null);
		}

		[Test]
		public void Test_AddedFile_Hits()
		{
			InMemoryCache cache = CreateCache();
			const string TEST_DATA = "Hello, World!";
			const string TEST_PATH = "/hello.txt";
			cache.Set(TEST_PATH, Encoding.UTF8.GetBytes(TEST_DATA), new DistributedCacheEntryOptions());
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cache.Count, Is.EqualTo(1));
				Assert.That(cache.Size, Is.EqualTo(TEST_DATA.Length));
				Assert.That(cache.Keys, Is.EquivalentTo([TEST_PATH]));
			}
			Assert.That(cache.Get(TEST_PATH), Is.EqualTo(Encoding.UTF8.GetBytes(TEST_DATA)));
		}

		[TestCase(0, true)]
		[TestCase(1, true)]
		[TestCase(1000, true)]
		[TestCase(1001, false)]
		[TestCase(10000, false)]
		public async Task Test_AddedFile_TooLarge(int size, bool shouldPass)
		{
			InMemoryCache cache = CreateCache(options => options.MaxSize = 1);
			const string TEST_PATH = "/hello.txt";
			string testData = new string('*', size);
			cache.Set(TEST_PATH, Encoding.UTF8.GetBytes(testData), new DistributedCacheEntryOptions());

			await Task.Delay(100); // give the compacting task enough time to finish

			if (shouldPass)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cache.Count, Is.EqualTo(1));
					Assert.That(cache.Size, Is.EqualTo(testData.Length));
					Assert.That(cache.Keys, Is.EquivalentTo([TEST_PATH]));
				}
				Assert.That(cache.Get(TEST_PATH), Is.Not.Null);
			} else
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(cache.Count, Is.Zero);
					Assert.That(cache.Size, Is.Zero);
					Assert.That(cache.Keys, Is.Empty);
				}
				Assert.That(cache.Get(TEST_PATH), Is.Null);
			}
		}

		[Test]
		public void Test_Size_FollowsReplaceAndRemove()
		{
			InMemoryCache cache = CreateCache();

			cache.Set("/a", new byte[10], new DistributedCacheEntryOptions());
			cache.Set("/b", new byte[5], new DistributedCacheEntryOptions());
			Assert.That(cache.Size, Is.EqualTo(15));

			// replacing an entry counts only the new value
			cache.Set("/a", new byte[4], new DistributedCacheEntryOptions());
			Assert.That(cache.Size, Is.EqualTo(9));

			cache.Remove("/b");
			Assert.That(cache.Size, Is.EqualTo(4));

			cache.Remove("/does-not-exist");
			Assert.That(cache.Size, Is.EqualTo(4));
		}

		[Test]
		public async Task Test_ZeroMaxAge_NeverExpires()
		{
			// a MaxAge of zero means "no expiration", not "expire immediately"
			InMemoryCache cache = CreateCache(configureCache: options => options.MaxAge = TimeSpan.Zero);

			cache.Set("/hello.txt", Encoding.UTF8.GetBytes("Hello, World!"), new DistributedCacheEntryOptions());

			await Task.Delay(TimeSpan.FromMilliseconds(500));

			Assert.That(cache.Get("/hello.txt"), Is.Not.Null);
		}

		[Test]
		public async Task Test_OldItems_AreEvicted()
		{
			var maxAge = TimeSpan.FromSeconds(1);
			InMemoryCache cache = CreateCache(configureCache: options => options.MaxAge = maxAge);

			const string TEST_PATH = "/hello.txt";
			const string TEST_DATA = "Hello, World!";

			var bytes = Encoding.UTF8.GetBytes(TEST_DATA);

			var weakRef = new WeakReference(bytes);

			Assert.That(weakRef.IsAlive, Is.True);

			cache.Set(TEST_PATH, bytes, new DistributedCacheEntryOptions());

			Assert.That(cache.Get(TEST_PATH), Is.Not.Null);

			await Task.Delay(maxAge + TimeSpan.FromSeconds(1)); // wait for the purge interval with a small margin
			Assert.That(cache.Get(TEST_PATH), Is.Null);

#if RELEASE
			// Also test if we don't have any memory leaks, by forcing a GC and waiting for it to finish
			// due to some trickery that happens in Debug mode, this test would always fail in Debug mode
			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.That(weakRef.IsAlive, Is.False);
#endif
		}
	}
}
