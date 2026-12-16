using Microsoft.Net.Http.Headers;

namespace SimpleCDN.Helpers
{
	/// <summary>
	/// Implements HTTP content negotiation (RFC 9110, section 12) for the <c>Accept</c> and <c>Accept-Encoding</c> headers.
	/// </summary>
	internal static class ContentNegotiation
	{
		/// <summary>
		/// The content codings SimpleCDN can produce, besides <see cref="CompressionAlgorithm.None"/>.
		/// </summary>
		internal static readonly CompressionAlgorithm[] SupportedEncodings =
		[
			CompressionAlgorithm.GZip,
			CompressionAlgorithm.Deflate,
			CompressionAlgorithm.Brotli,
#if NET11_0_OR_GREATER
			CompressionAlgorithm.Zstd,
#endif
		];

		/// <summary>
		/// Picks the encoding to send: the supported encoding the client weighs highest (its q-value),
		/// and among equally weighted ones the one SimpleCDN considers best.
		/// Returns <see cref="CompressionAlgorithm.None"/> when the client accepts none of them.
		/// </summary>
		public static CompressionAlgorithm SelectEncoding(IList<StringWithQualityHeaderValue> acceptEncoding)
		{
			CompressionAlgorithm best = CompressionAlgorithm.None;
			double bestQuality = 0;

			foreach (CompressionAlgorithm algorithm in SupportedEncodings)
			{
				double quality = GetQuality(acceptEncoding, algorithm);

				if (quality <= 0)
					continue;

				if (quality > bestQuality
					|| (quality == bestQuality && algorithm.SizeGrade + algorithm.SpeedGrade > best.SizeGrade + best.SpeedGrade))
				{
					best = algorithm;
					bestQuality = quality;
				}
			}

			return best;
		}

		/// <summary>
		/// Whether the client accepts content encoded with <paramref name="algorithm"/>.
		/// <see cref="CompressionAlgorithm.None"/> (identity) is always considered acceptable.
		/// </summary>
		public static bool Accepts(IList<StringWithQualityHeaderValue> acceptEncoding, CompressionAlgorithm algorithm)
		{
			return algorithm == CompressionAlgorithm.None || GetQuality(acceptEncoding, algorithm) > 0;
		}

		/// <summary>
		/// Gets the q-value the client gives to <paramref name="algorithm"/>: from an entry naming it,
		/// otherwise from a <c>*</c> entry, otherwise 0.
		/// </summary>
		private static double GetQuality(IList<StringWithQualityHeaderValue> acceptEncoding, CompressionAlgorithm algorithm)
		{
			double? wildcard = null;

			foreach (StringWithQualityHeaderValue entry in acceptEncoding)
			{
				if (entry.Value.Equals("*", StringComparison.Ordinal))
				{
					wildcard = entry.Quality ?? 1;
				} else if (CompressionAlgorithm.FromName(entry.Value.ToString()) == algorithm)
				{
					return entry.Quality ?? 1;
				}
			}

			return wildcard ?? 0;
		}

		/// <summary>
		/// Whether a response of <paramref name="mediaType"/> is acceptable according to the <c>Accept</c> header.
		/// The most specific matching range decides (<c>text/html</c> over <c>text/*</c> over <c>*/*</c>),
		/// and a range with <c>q=0</c> refuses the type. An empty header accepts everything.
		/// </summary>
		public static bool AcceptsMediaType(IList<MediaTypeHeaderValue> accept, string mediaType)
		{
			if (accept.Count == 0)
				return true;

			var responseType = new MediaTypeHeaderValue(mediaType);

			MediaTypeHeaderValue? mostSpecific = null;

			foreach (MediaTypeHeaderValue range in accept)
			{
				if (!responseType.IsSubsetOf(range))
					continue;

				if (mostSpecific is null || Specificity(range) > Specificity(mostSpecific))
					mostSpecific = range;
			}

			return mostSpecific is not null && (mostSpecific.Quality ?? 1) > 0;

			static int Specificity(MediaTypeHeaderValue range)
				=> range.MatchesAllTypes ? 0 : range.MatchesAllSubTypes ? 1 : 2;
		}
	}
}
