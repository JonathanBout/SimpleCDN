using SimpleCDN.Helpers;
using System.Diagnostics;

namespace SimpleCDN.Services.Caching.Implementations
{
	partial class InMemoryCache
	{
		private CancellationTokenSource? _purgeCTS;

		private Task? _purgeTask;

		/// <summary>
		/// Notifies the cache that there are new items that may need to be purged in the future.
		/// </summary>
		private void Purge()
		{
			if (_purgeTask is not { IsCompleted: false })
			{
				// if the task is not running anymore or the token is cancelled, restart the task
				_purgeCTS?.Cancel();
				_purgeCTS?.Dispose();
				var cts = new CancellationTokenSource();
				_purgeCTS = cts;
				_purgeTask = Task.Run(() => PurgeLoop(cts.Token));
			}
		}

		private async Task PurgeLoop(CancellationToken token)
		{
			while (!token.IsCancellationRequested)
			{
				TimeSpan maxAge = _cacheOptions.CurrentValue.MaxAge;

				// a MaxAge of zero means entries never expire.
				// if there are no items in the cache, there is no need to purge either.
				// In both cases we stop the background task until there are new items.
				if (maxAge <= TimeSpan.Zero || _dictionary.IsEmpty)
				{
					return;
				}

				TimeSpan oldestAge = Stopwatch.GetElapsedTime(_dictionary.Values.Select(wrapper => wrapper.AccessedAt).DefaultIfEmpty(Stopwatch.GetTimestamp()).Min());

				if (oldestAge > maxAge)
				{
					ActualPurge(maxAge);
					continue;
				}

				try
				{
					await Task.Delay(maxAge - oldestAge, token);
				} catch (OperationCanceledException)
				{
					return;
				}

				ActualPurge(maxAge);
			}
		}

		private void ActualPurge(TimeSpan maxAge)
		{
			var now = Stopwatch.GetTimestamp();
			foreach ((string key, ValueWrapper wrapper) in _dictionary)
			{
				if (Stopwatch.GetElapsedTime(wrapper.AccessedAt, now) > maxAge)
				{
					TryRemoveEntry(key);
				}
			}
		}

		private void DisposePurging()
		{
			_purgeCTS?.Cancel();
			// Wait 10 ms for the task to finish gracefully
			_purgeTask?.Wait(10);
			_purgeCTS?.Dispose();
		}
	}
}
