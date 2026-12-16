using SimpleCDN.Helpers;

namespace SimpleCDN.Tests.Unit;

public class CompressionAlgorithmTests
{
	[Test]
	public void MostPreferred_WithoutZstd_PicksBrotli()
	{
		var preferred = CompressionAlgorithm.MostPreferred(PerformancePreference.None, "gzip", "deflate", "br");

		Assert.That(preferred, Is.EqualTo(CompressionAlgorithm.Brotli));
	}

#if NET11_0_OR_GREATER
	[TestCase(PerformancePreference.None, "zstd")]
	[TestCase(PerformancePreference.Speed, "zstd")]
	[TestCase(PerformancePreference.Size, "br")]
	public void MostPreferred_WithZstd(PerformancePreference preference, string expected)
	{
		var preferred = CompressionAlgorithm.MostPreferred(preference, "gzip", "deflate", "br", "zstd");

		Assert.That(preferred.HttpName, Is.EqualTo(expected));
	}

	[Test]
	public void FromName_Zstd()
	{
		Assert.That(CompressionAlgorithm.FromName("zstd"), Is.EqualTo(CompressionAlgorithm.Zstd));
	}
#else
	[Test]
	public void FromName_Zstd_IsNotSupported()
	{
		// without a Zstandard compressor, zstd must never be chosen over an algorithm we can serve
		Assert.That(CompressionAlgorithm.FromName("zstd"), Is.EqualTo(CompressionAlgorithm.None));
	}
#endif
}
