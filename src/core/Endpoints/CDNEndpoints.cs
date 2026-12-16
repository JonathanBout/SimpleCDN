using Microsoft.AspNetCore.Http.Headers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using SimpleCDN.Services;
using SimpleCDN.Services.Caching;
using SimpleCDN.Services.Compression;

namespace SimpleCDN.Endpoints
{
	/// <summary>
	/// A dummy class for the logger type.
	/// </summary>
	internal class CDN;

	/// <summary>
	/// Contains extension methods for mapping SimpleCDN endpoints.
	/// </summary>
	public static class CDNEndpoints
	{
		/// <summary>
		/// Maps the SimpleCDN endpoints to the provided builder.
		/// </summary>
		/// <returns>
		/// The <typeparamref name="T"/> after mapping the SimpleCDN endpoints.
		/// </returns>
		public static T MapSimpleCDN<T>(this T builder) where T : IEndpointRouteBuilder
		{
#if DEBUG
			// cache debug view. Only available in debug builds, as it exposes internal cache data
			builder.MapGet(GlobalConstants.SystemFilesRelativePath + "/server/cache", (ICacheManager cache) => cache.GetDebugView());

#endif
			builder.MapMethods($"{{*{GlobalConstants.CDNRouteValueKey}}}", [HttpMethods.Get, HttpMethods.Head],
			([FromRoute(Name = GlobalConstants.CDNRouteValueKey)] string? route,
				ICDNLoader loader,
				HttpContext ctx,
				ILogger<CDN> logger,
				ICompressionManager compressionManager,
				IOptionsSnapshot<CDNConfiguration> options) =>
			{
				ctx.Response.Headers.Server = "SimpleCDN";
				if (options.Value.BlockRobots)
				{
					ctx.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
				}

				if (route is null)
				{
					if (ctx.Request.Path.Value?.EndsWith('/') is true)
					{
						route = "/";
					} else
					{
						route = "";
					}
				}

				try
				{
					RequestHeaders requestHeaders = ctx.Request.GetTypedHeaders();
					IList<StringWithQualityHeaderValue> acceptEncoding = requestHeaders.AcceptEncoding;

					CompressionAlgorithm preferredEncoding = ContentNegotiation.SelectEncoding(acceptEncoding);

					// the loader returns the file in the preferred encoding when that is worthwhile,
					// and caches the compressed variant so it isn't compressed again on the next request
					if (loader.GetFile(route, preferredEncoding) is CDNFile file)
					{
						if (file is RedirectCDNFile redirect)
						{
							return Results.Redirect(GetRedirectDestination(ctx.Request, route, redirect.Destination), redirect.Permanent);
						}

						// check if the client accepts the file's media type
						if (!ContentNegotiation.AcceptsMediaType(requestHeaders.Accept, file.MediaType))
						{
							return Results.StatusCode(StatusCodes.Status406NotAcceptable);
						}

						if (file is BigCDNFile bigFile) // file was too big to load into memory
						{
							return Results.File(bigFile.FilePath, bigFile.MediaType, lastModified: bigFile.LastModified, enableRangeProcessing: true);
						}

						// the response body depends on Accept-Encoding, so shared caches (proxies, CDNs in front of us)
						// must not hand a compressed response to a client that didn't ask for it
						ctx.Response.Headers.Vary = HeaderNames.AcceptEncoding;

						// the content may be the cached buffer itself: send it as-is, without copying it
						ReadOnlyMemory<byte> content = file.ContentMemory;
						CompressionAlgorithm algorithm = file.Compression;

						if (!ContentNegotiation.Accepts(acceptEncoding, algorithm))
						{
							// client doesn't accept the file's compression algorithm
							content = compressionManager.Decompress(algorithm, content.Span);
							algorithm = CompressionAlgorithm.None;
						}

						// set the content encoding header
						if (algorithm != CompressionAlgorithm.None)
						{
							ctx.Response.Headers.ContentEncoding = algorithm.HttpName;
						}

						return Results.Bytes(content, file.MediaType,
							enableRangeProcessing: true,
							lastModified: file.LastModified,
							entityTag: CreateEntityTag(file.LastModified, content.Length, algorithm));
					}
				} catch (Exception ex)
				{
					logger.LogError(ex, "Failed loading file or index at '{path}'", route.ForLog());
					return Results.InternalServerError();
				}

				return Results.NotFound();
			});

			return builder;
		}

		/// <summary>
		/// Creates an entity tag for a response body, so clients can revalidate with <c>If-None-Match</c> and get a 304.
		/// Each encoding of the same file is a different representation, so it gets a different tag.
		/// </summary>
		internal static EntityTagHeaderValue CreateEntityTag(DateTimeOffset lastModified, int length, CompressionAlgorithm encoding)
		{
			string tag = encoding == CompressionAlgorithm.None
				? $"\"{lastModified.UtcTicks:x}-{length:x}\""
				: $"\"{lastModified.UtcTicks:x}-{length:x}-{encoding.HttpName}\"";

			return new EntityTagHeaderValue(tag);
		}

		/// <summary>
		/// Builds the absolute URL path to redirect to, for a <paramref name="destination"/> relative to the CDN root.
		/// </summary>
		/// <param name="request">The current request.</param>
		/// <param name="route">The part of the request path that is relative to the CDN root.</param>
		/// <param name="destination">The redirect destination, relative to the CDN root.</param>
		internal static string GetRedirectDestination(HttpRequest request, string route, string destination)
		{
			// the CDN root is the request path without the CDN-relative route at its end
			// (the CDN may be mapped under a prefix, or the app may run under a path base)
			string requestPath = request.Path.Value ?? "";
			string cdnRoot = route.Length > 0 && requestPath.EndsWith(route, StringComparison.Ordinal)
				? requestPath[..^route.Length]
				: requestPath;

			string fullDestination = request.PathBase.Value + cdnRoot.TrimEnd('/') + "/" + destination.TrimStart('/');

			// never produce a protocol-relative URL like //example.com, which would redirect to another host
			return "/" + fullDestination.TrimStart('/');
		}
	}
}
