using SimpleCDN.Cache;
using SimpleCDN.Helpers;
using SimpleCDN.Services;
using System.Runtime.InteropServices;

namespace SimpleCDN.Tests.Unit;

public class ContentMemoryTests
{
	private static byte[] UnderlyingArray(ReadOnlyMemory<byte> memory)
	{
		Assert.That(MemoryMarshal.TryGetArray(memory, out ArraySegment<byte> segment), Is.True);
		return segment.Array!;
	}

	[Test]
	public void CDNFile_FromArray_SharesTheArray()
	{
		byte[] content = [1, 2, 3];

		var file = new CDNFile(content, "text/plain", DateTimeOffset.UnixEpoch, CompressionAlgorithm.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Content, Is.SameAs(content));
			Assert.That(UnderlyingArray(file.ContentMemory), Is.SameAs(content));
			Assert.That(file.ContentMemory.Length, Is.EqualTo(3));
		}
	}

	[Test]
	public void CDNFile_FromSlice_CopiesOnlyWhenContentIsRead()
	{
		byte[] buffer = [0, 1, 2, 3, 0];

		var file = new CDNFile(buffer.AsMemory(1, 3), "text/plain", DateTimeOffset.UnixEpoch, CompressionAlgorithm.None);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(UnderlyingArray(file.ContentMemory), Is.SameAs(buffer));
			byte[] firstRead = file.Content;
			Assert.That(firstRead, Is.EqualTo(new byte[] { 1, 2, 3 }));
			// the copy is made once
			Assert.That(file.Content, Is.SameAs(firstRead));
		}
	}

	[Test]
	public void CDNFile_FromWholeArrayMemory_ContentIsThatArray()
	{
		byte[] content = [1, 2, 3];

		var file = new CDNFile(content.AsMemory(), "text/plain", DateTimeOffset.UnixEpoch, CompressionAlgorithm.None);

		Assert.That(file.Content, Is.SameAs(content));
	}

	[Test]
	public void CDNFile_With_KeepsContentAndMemoryInSync()
	{
		var file = new CDNFile(new byte[] { 1 }, "text/plain", DateTimeOffset.UnixEpoch, CompressionAlgorithm.None);

		CDNFile changed = file with { Content = [7, 8] };

		Assert.That(changed.ContentMemory.ToArray(), Is.EqualTo(new byte[] { 7, 8 }));
	}

	[Test]
	public void CachedFile_FromBytes_DoesNotCopyTheContent()
	{
		var original = new CachedFile
		{
			Content = [1, 2, 3, 4],
			MimeType = MimeType.Plain,
			LastModified = DateTimeOffset.UnixEpoch,
			Size = 4
		};

		byte[] serialized = original.GetBytes();
		CachedFile? read = CachedFile.FromBytes(serialized);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(read, Is.Not.Null);
			Assert.That(UnderlyingArray(read!.ContentMemory), Is.SameAs(serialized));
			Assert.That(read.ContentMemory.ToArray(), Is.EqualTo(original.Content));
			Assert.That(read.Content, Is.EqualTo(original.Content));
			Assert.That(read.Size, Is.EqualTo(4));
		}
	}

	[Test]
	public void CachedFile_ContentAndContentMemory_StayInSync()
	{
		var file = new CachedFile
		{
			Content = [1, 2, 3],
			MimeType = MimeType.Plain,
			Size = 3
		};

		file.ContentMemory = new byte[] { 9, 9 };

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Content, Is.EqualTo(new byte[] { 9, 9 }));
			Assert.That(file.Size, Is.EqualTo(2));
		}
	}

	[Test]
	public void CachedFile_FromBytes_NegativeContentSize_ReturnsNull()
	{
		byte[] corrupt = new byte[64];
		corrupt[0] = 0xFF;
		corrupt[1] = 0xFF;
		corrupt[2] = 0xFF;
		corrupt[3] = 0xFF; // content size -1

		Assert.That(CachedFile.FromBytes(corrupt), Is.Null);
	}
}
