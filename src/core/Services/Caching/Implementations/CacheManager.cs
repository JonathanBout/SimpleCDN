using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using SimpleCDN.Cache;
using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace SimpleCDN.Services.Caching.Implementations
{
	internal class CacheManager(ICacheImplementationResolver cacheResolver, IOptionsMonitor<CacheConfiguration> options, ILogger<CacheManager> logger) : ICacheManager
	{
		private IDistributedCache Cache => cacheResolver.Implementation;
		private readonly IOptionsMonitor<CacheConfiguration> _options = options;
		private readonly ILogger<CacheManager> _logger = logger;
#if DEBUG
		private readonly Lock _durationsLock = new();
		private readonly List<ushort> _durations = new(100);
		private ulong _hitCount = 0;
		private ulong _missCount = 0;
#endif
		public bool TryGetValue(string key, [NotNullWhen(true)] out CachedFile? value)
		{
			var start = Stopwatch.GetTimestamp();

			byte[]? bytes;

			try
			{
				bytes = Cache.Get(key);
			} catch (Exception ex)
			{
				_logger.LogError(ex, "Error while trying to get {Key} from cache", key);
#if DEBUG
				_missCount++;
#endif
				value = null;
				return false;
			}

			TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
#if DEBUG
			lock (_durationsLock)
			{
				if (_durations.Count == int.MaxValue - 10)
				{
					// if we are about to run out of space,
					// remove about half of the durations to make room for new ones.
					// this has the nice side effect of newer values having a greater
					// impact on the end result
					_durations.RemoveAll(_ => Random.Shared.NextDouble() > .5);
				}

				_durations.Add((ushort)elapsed.TotalMilliseconds);
			}

			// increment hit or miss count
			Interlocked.Increment(ref bytes is not { Length: > 0 } ? ref _missCount : ref _hitCount);
#endif
			if (bytes is null || bytes.Length == 0)
			{
				if (_logger.IsEnabled(LogLevel.Information))
					_logger.LogInformation("Cache MISS for {Key} in {Duration:0} ms", key, elapsed.TotalMilliseconds);
				value = null;
				return false;
			}

			if (_logger.IsEnabled(LogLevel.Debug))
				_logger.LogDebug("Cache HIT for {Key} in {Duration:0} ms", key, elapsed.TotalMilliseconds);

			value = CachedFile.FromBytes(bytes);

			return value is not null;
		}

		public void CacheFile(string path, CachedFile file)
		{
			// this config is not used by the local in-memory cache provider (it takes the MaxAge directly from the configuration),
			// but for example Redis does use it
			var itemConfig = new DistributedCacheEntryOptions
			{
				// Use sliding expiration if max age is set.
				// Because cached file is automatically invalidated when the file is updated, we can do this safely
				SlidingExpiration = _options.CurrentValue.MaxAge > TimeSpan.Zero ? _options.CurrentValue.MaxAge : null,
			};
			// don't make the request wait for a (possibly remote) cache write,
			// but do make sure a failure ends up in the logs instead of vanishing as an unobserved task exception
			_ = SetAsync(path, file.GetBytes(), itemConfig);
		}

		private async Task SetAsync(string path, byte[] bytes, DistributedCacheEntryOptions itemConfig)
		{
			try
			{
				await Cache.SetAsync(path, bytes, itemConfig);
			} catch (Exception ex)
			{
				_logger.LogError(ex, "Error while trying to add {Key} to the cache", path.ForLog());
			}
		}

		public void CacheFile(string path, byte[] content, int realSize, DateTimeOffset lastModified, MimeType mimeType, CompressionAlgorithm compression)
		{
			var file = new CachedFile
			{
				Content = content,
				LastModified = lastModified,
				MimeType = mimeType,
				Compression = compression,
				Size = realSize
			};

			CacheFile(path, file);
		}

		public bool TryRemove(string key)
		{
			Cache.Remove(key);
			return true;
		}

		public bool TryRemove(string key, [NotNullWhen(true)] out CachedFile? value)
		{
			if (TryGetValue(key, out value))
				return TryRemove(key);
			return false;
		}

		public bool CanCache(long size) => size < _options.CurrentValue.MaxItemSize * 1000; // * 1000 to convert from kB to B

#if DEBUG // These methods and classes are used to provide a debug view of the cache manager
		public object GetDebugView()
		{
			lock (_durationsLock)
			{
				if (Cache is ICacheDebugInfoProvider debugInfoProvider)
				{
					return new DebugView(
						debugInfoProvider.GetType().Name,
						[.. _durations],
						debugInfoProvider.GetDebugInfo(),
						_hitCount, _missCount
					);
				}

				return new DetailedDebugView(Cache.GetType().Name, _durations,
						_hitCount, _missCount);
			}
		}
	}

	internal class BasicDebugView(string implementation, ulong hitCount, ulong missCount)
	{
		public string Implementation { get; } = implementation;
		public ulong HitCount { get; } = hitCount;
		public ulong MissCount { get; } = missCount;
	}

	internal class DetailedDebugView : BasicDebugView
	{
		public double AverageDuration { get; }
		public double MaxDuration { get; }
		public double MinDuration { get; }

		public double Percentile50 { get; }
		public double Percentile90 { get; }
		public double Percentile95 { get; }
		public double Percentile99 { get; }

		public int TotalDurations { get; }

		public DetailedDebugView(string implementation,
						   List<ushort> durations,
						   ulong hitCount,
						   ulong missCount) : base(implementation, hitCount, missCount)
		{
			if (durations.Count > 0)
			{
				AverageDuration = durations.Average(v => (double)v);
				MaxDuration = durations.Max();
				MinDuration = durations.Min();
				Percentile50 = Percentile(durations, 0.5);
				Percentile90 = Percentile(durations, 0.9);
				Percentile95 = Percentile(durations, 0.95);
				Percentile99 = Percentile(durations, 0.99);
			}
			TotalDurations = durations.Count;
		}

		/// <summary>
		/// Calculates the percentile of the given durations.
		/// </summary>
		private static double Percentile(List<ushort> durations, double percentile)
		{
			var sorted = durations.Order().ToArray();
			var index = (int)(percentile * sorted.Length);
			return sorted[index];
		}
	}

	internal class DebugView(string implementation,
						  List<ushort> durations,
						  object details,
						  ulong hitCount,
						  ulong missCount) : DetailedDebugView(implementation, durations, hitCount, missCount)
	{
		public object Details { get; } = details;
#endif
	}
}
