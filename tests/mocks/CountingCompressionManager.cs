using SimpleCDN.Helpers;
using SimpleCDN.Services.Compression;

namespace SimpleCDN.Tests.Mocks
{
	/// <summary>
	/// A compression manager that "compresses" by keeping the first half of the data, and counts how often it does.
	/// </summary>
	public class CountingCompressionManager : ICompressionManager
	{
		public int CompressCalls { get; private set; }

		public bool Compress(CompressionAlgorithm algorithm, Span<byte> data, out int newLength)
		{
			CompressCalls++;
			newLength = data.Length / 2;
			return true;
		}

		public Stream Compress(CompressionAlgorithm algorithm, Stream data) => data;
		public byte[] Decompress(CompressionAlgorithm algorithm, ReadOnlySpan<byte> data) => data.ToArray();
		public Stream Decompress(CompressionAlgorithm algorithm, Stream data) => data;
	}
}
