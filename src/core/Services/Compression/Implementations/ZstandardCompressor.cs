#if NET11_0_OR_GREATER
using SimpleCDN.Helpers;
using System.IO.Compression;

namespace SimpleCDN.Services.Compression.Implementations
{
	/// <summary>
	/// Compresses data with Zstandard (<c>Content-Encoding: zstd</c>), which is part of the base class library since .NET 11.
	/// </summary>
	/// <remarks>
	/// The default compression level (3) keeps the window size well below the 8 MB that RFC 9659 allows for HTTP content coding.
	/// </remarks>
	internal class ZstandardCompressor : CompressorBase
	{
		public override CompressionAlgorithm Algorithm => CompressionAlgorithm.Zstd;

		public override int MinimumSize => 50;

		public override Stream Compress(Stream data) => new ZstandardStream(data, CompressionMode.Compress, true);

		public override Stream Decompress(Stream data) => new ZstandardStream(data, CompressionMode.Decompress, true);
	}
}
#endif
