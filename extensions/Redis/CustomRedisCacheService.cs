using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using SimpleCDN.Configuration;
using StackExchange.Redis;
using StackExchange.Redis.KeyspaceIsolation;

namespace SimpleCDN.Extensions.Redis
{
	internal sealed class CustomRedisCacheService(IOptionsMonitor<RedisCacheConfiguration> options, IOptionsMonitor<CacheConfiguration> cacheOptions)
		: IRedisCacheService, IAsyncDisposable, IDisposable
	{
		private readonly IOptionsMonitor<RedisCacheConfiguration> options = options;
		private readonly IOptionsMonitor<CacheConfiguration> cacheOptions = cacheOptions;

		private readonly Lock _connectionLock = new();
		private ConnectionMultiplexer? _redisConnection;
		private (string ConnectionString, string ClientName) _connectedWith;

		private RedisCacheConfiguration Configuration => options.CurrentValue;

		/// <summary>
		/// The expiry to apply to entries: sliding, by refreshing it on every read.
		/// <see langword="null"/> when <see cref="CacheConfiguration.MaxAge"/> is zero, which means entries never expire.
		/// </summary>
		internal static TimeSpan? GetExpiry(CacheConfiguration configuration)
			=> configuration.MaxAge > TimeSpan.Zero ? configuration.MaxAge : null;

		private TimeSpan? Expiry => GetExpiry(cacheOptions.CurrentValue);

		private Expiration SetExpiration => Expiry is TimeSpan expiry ? expiry : Expiration.Default;

		/// <summary>
		/// Gets the shared Redis connection, creating it on first use.
		/// </summary>
		/// <remarks>
		/// A <see cref="ConnectionMultiplexer"/> is meant to be created once and shared: it reconnects on its own after a
		/// connection drop, so it is only replaced when the connection settings change. It is created with
		/// <see cref="ConfigurationOptions.AbortOnConnectFail"/> off, so an unreachable Redis server doesn't block
		/// or fail requests; cache operations fail fast and SimpleCDN treats them as cache misses until Redis is back.
		/// </remarks>
		public ConnectionMultiplexer GetRedisConnection()
		{
			RedisCacheConfiguration configuration = Configuration;
			var settings = (configuration.ConnectionString, configuration.ClientName);

			if (_redisConnection is { } existing && _connectedWith == settings)
			{
				return existing;
			}

			lock (_connectionLock)
			{
				if (_redisConnection is { } current && _connectedWith == settings)
				{
					return current;
				}

				ConfigurationOptions redisOptions = ConfigurationOptions.Parse(configuration.ConnectionString);
				redisOptions.ClientName = configuration.ClientName;
				redisOptions.AbortOnConnectFail = false;
				// while Redis is unreachable, fail cache operations immediately (a cache miss) instead of
				// queueing them and making every request wait for the command timeout
				redisOptions.BacklogPolicy = BacklogPolicy.FailFast;

				ConnectionMultiplexer? previous = _redisConnection;

				_redisConnection = ConnectionMultiplexer.Connect(redisOptions);
				_connectedWith = settings;

				// the settings changed: let in-flight operations on the old connection finish, then close it
				previous?.Close(allowCommandsToComplete: true);
				previous?.Dispose();

				return _redisConnection;
			}
		}

		/// <inheritdoc cref="GetRedisConnection"/>
		public Task<ConnectionMultiplexer> GetRedisConnectionAsync()
		{
			// with AbortOnConnectFail turned off, connecting doesn't wait for the server, so this doesn't block
			return Task.FromResult(GetRedisConnection());
		}

		private IDatabase GetDatabase() => GetRedisConnection().GetDatabase().WithKeyPrefix(Configuration.KeyPrefix);

		public byte[]? Get(string key)
		{
			return GetDatabase().StringGetSetExpiry(key, Expiry);
		}

		public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
		{
			token.ThrowIfCancellationRequested();
			return await GetDatabase().StringGetSetExpiryAsync(key, Expiry);
		}

		public void Refresh(string key)
		{
			if (Expiry is TimeSpan expiry)
			{
				GetDatabase().KeyExpire(key, expiry);
			}
		}

		public async Task RefreshAsync(string key, CancellationToken token = default)
		{
			token.ThrowIfCancellationRequested();

			if (Expiry is TimeSpan expiry)
			{
				await GetDatabase().KeyExpireAsync(key, expiry);
			}
		}

		public void Remove(string key)
		{
			GetDatabase().KeyDelete(key);
		}

		public async Task RemoveAsync(string key, CancellationToken token = default)
		{
			token.ThrowIfCancellationRequested();
			await GetDatabase().KeyDeleteAsync(key);
		}

		public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
		{
			GetDatabase().StringSet(key, value, SetExpiration);
		}

		public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
		{
			token.ThrowIfCancellationRequested();
			await GetDatabase().StringSetAsync(key, value, SetExpiration);
		}

		public ValueTask DisposeAsync()
		{
			return _redisConnection?.DisposeAsync() ?? ValueTask.CompletedTask;
		}

		public void Dispose() => _redisConnection?.Dispose();
	}
}
