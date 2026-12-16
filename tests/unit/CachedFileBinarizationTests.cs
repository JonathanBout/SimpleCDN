using SimpleCDN.Cache;
using SimpleCDN.Helpers;
using System.Buffers.Binary;
using System.Text;

namespace SimpleCDN.Tests.Unit
{
	[TestFixture]
	public class CachedFileBinarizationTests
	{
		[TestCase]
		public void ConvertToFrom()
		{
			var file = new CachedFile
			{
				Content = Encoding.UTF8.GetBytes("Hello, World!"),
				Compression = CompressionAlgorithm.None,
				MimeType = MimeType.Plain,
				LastModified = DateTimeOffset.Now,
				Size = 0 // can be anything as the content is not compressed
			};

			var bytes = file.GetBytes();
			var newFile = CachedFile.FromBytes(bytes);

			Assert.That(newFile, Is.Not.Null);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(newFile!.Content, Is.EqualTo(file.Content));
				Assert.That(newFile.Compression, Is.EqualTo(file.Compression));
				Assert.That(newFile.MimeType, Is.EqualTo(file.MimeType));
				Assert.That(newFile.LastModified, Is.EqualTo(file.LastModified));
				Assert.That(newFile.Size, Is.EqualTo(file.Size));
			}
		}

		[TestCase]
		public void FromBytes_UnknownCompressionId_ReturnsNull()
		{
			var file = new CachedFile
			{
				Content = Encoding.UTF8.GetBytes("Hello, World!"),
				Compression = CompressionAlgorithm.None,
				MimeType = MimeType.Plain,
				LastModified = DateTimeOffset.Now,
				Size = 13
			};

			var bytes = file.GetBytes();

			// the compression id directly follows the content size
			BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(sizeof(int)), 999);

			Assert.That(CachedFile.FromBytes(bytes), Is.Null);
		}

#if NET11_0_OR_GREATER
		[TestCase]
		public void ConvertToFrom_Zstd()
		{
			var file = new CachedFile
			{
				Content = [1, 2, 3, 4],
				Compression = CompressionAlgorithm.Zstd,
				MimeType = MimeType.Plain,
				LastModified = DateTimeOffset.Now,
				Size = 100
			};

			var newFile = CachedFile.FromBytes(file.GetBytes());

			Assert.That(newFile?.Compression, Is.EqualTo(CompressionAlgorithm.Zstd));
		}
#endif
	}
}
