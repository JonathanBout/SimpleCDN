using SimpleCDN.Helpers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace SimpleCDN.Cache
{
	/// <summary>
	/// Represents a file that has been cached by the <see cref="Services.Caching.ICacheManager"/>.
	/// </summary>
	public class CachedFile
	{
		private int _size;
		private byte[]? _content;
		private ReadOnlyMemory<byte> _contentMemory;

		/// <summary>
		/// Creates an empty <see cref="CachedFile"/>; set its required members with an object initializer.
		/// </summary>
		public CachedFile() { }

		/// <summary>
		/// Creates a <see cref="CachedFile"/> whose content is a slice of a larger buffer, without copying it.
		/// </summary>
#pragma warning disable CS8618 // Content is derived from ContentMemory on first use, so it is never null
		[SetsRequiredMembers]
		internal CachedFile(ReadOnlyMemory<byte> content, int size, MimeType mimeType, DateTimeOffset lastModified, CompressionAlgorithm compression)
		{
			_contentMemory = content;
			Compression = compression;
			Size = size;
			MimeType = mimeType;
			LastModified = lastModified;
		}
#pragma warning restore CS8618

		/// <summary>
		/// The compression algorithm used to compress the content.
		/// </summary>
		public CompressionAlgorithm Compression { get; set; } = CompressionAlgorithm.None;

		/// <summary>
		/// The size of the content before compression.
		/// </summary>
		public required int Size
		{
			get
			{
				if (Compression == CompressionAlgorithm.None || _size <= 0)
				{
					return _contentMemory.Length;
				}

				return _size;
			}
			set
			{
				_size = value;
			}
		}

		/// <summary>
		/// The content of the file, compressed with <see cref="Compression"/>.
		/// </summary>
		/// <remarks>
		/// Prefer <see cref="ContentMemory"/>: when the content is a slice of a larger buffer (for example the cache entry it
		/// was read from), reading this property copies it into a new array, once.
		/// </remarks>
		public required byte[] Content
		{
			get => _content ??= _contentMemory.AsArray();
			set
			{
				_content = value;
				_contentMemory = value;
			}
		}

		/// <summary>
		/// The content of the file, compressed with <see cref="Compression"/>, without copying it.
		/// When <see cref="Content"/> was set to an array, this refers to that same array.
		/// </summary>
		public ReadOnlyMemory<byte> ContentMemory
		{
			get => _contentMemory;
			set
			{
				_contentMemory = value;
				_content = null;
			}
		}

		/// <summary>
		/// The MIME type of the content detected by SimpleCDN based on the file extension.
		/// For a list of supported MIME types, see <see cref="SimpleCDN.MimeType"/>.
		/// </summary>
		public required MimeType MimeType { get; set; }

		/// <summary>
		/// The last modified date of the file.
		/// </summary>
		public virtual DateTimeOffset LastModified { get; set; }

		/// <summary>
		/// Gets the size of a serialized <see cref="CachedFile"/> with the given content length.
		/// </summary>
		private static int GetSerializedSize(int contentLength) =>
			// content size
			sizeof(int)
			// compression algorithm id
			+ sizeof(uint)
			// content
			+ contentLength
			// actual size
			+ sizeof(int)
			// mime type id
			+ sizeof(uint)
			// last modified
			+ sizeof(long);

		/// <summary>
		/// Gets the serialized size of this <see cref="CachedFile"/>.
		/// </summary>
		private int SerializedSize => GetSerializedSize(_contentMemory.Length);

		/// <summary>
		/// Serializes this <see cref="CachedFile"/> to a new <see cref="byte"/>[].
		/// </summary>
		internal byte[] GetBytes()
		{
			var bytes = new byte[SerializedSize];
			Span<byte> span = bytes.AsSpan();
			GetBytes(span);
			return bytes;
		}

		/// <summary>
		/// Serializes this <see cref="CachedFile"/> into the given <see cref="Span{T}"/>.
		/// </summary>
		/// <exception cref="ArgumentException"></exception>
		internal virtual int GetBytes(Span<byte> bytes)
		{
			// format:
			//	content size				(int, 4 bytes)
			//	compression algorithm id	(uint, 4 bytes)
			//	content						(byte array, content size bytes)
			//	actual size					(int, 4 bytes) equal to content size if no compression
			//	mime type id				(uint, 4 bytes)
			//	last modified				(long, 8 bytes)

			if (bytes.Length < SerializedSize)
			{
				throw new ArgumentException($"Span is too short. Expected: {SerializedSize}. Actual: {bytes.Length}", nameof(bytes));
			}

			var offset = 0;

			// write content size
			BinaryPrimitives.WriteInt32LittleEndian(bytes[offset..], _contentMemory.Length);

			offset += sizeof(int);

			// write compression algorithm id
			BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], Compression.Id);

			offset += sizeof(uint);

			// write content
			_contentMemory.Span.CopyTo(bytes[offset..]);

			offset += _contentMemory.Length;

			// write uncompressed size
			BinaryPrimitives.WriteInt32LittleEndian(bytes[offset..], Size);

			offset += sizeof(int);

			// write mime type id
			BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], (uint)MimeType);

			offset += sizeof(uint);

			// write last modified
			BinaryPrimitives.WriteInt64LittleEndian(bytes[offset..], LastModified.UtcTicks);

			return offset + sizeof(long);
		}

		/// <summary>
		/// Reads a <see cref="CachedFile"/> from its serialized form. The content is not copied:
		/// <see cref="ContentMemory"/> refers to the slice of <paramref name="memory"/> that holds it,
		/// so <paramref name="memory"/> must not be changed afterwards.
		/// </summary>
		internal static CachedFile? FromBytes(ReadOnlyMemory<byte> memory)
		{
			ReadOnlySpan<byte> bytes = memory.Span;

			if (bytes.Length < sizeof(int))
			{
				return null;
			}

			var offset = 0;

			var contentSize = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);

			if (contentSize < 0 || bytes.Length < GetSerializedSize(contentSize))
			{
				return null;
			}

			offset += sizeof(int);

			if (!CompressionAlgorithm.TryFromId(BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]), out CompressionAlgorithm compression))
			{
				// compressed with an algorithm this build doesn't support: treat it as a cache miss
				return null;
			}

			offset += sizeof(uint);

			ReadOnlyMemory<byte> content = memory.Slice(offset, contentSize);

			offset += contentSize;

			var realSize = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);

			offset += sizeof(int);

			var mimeType = (MimeType)BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

			offset += sizeof(uint);

			var lastModified = new DateTimeOffset(BinaryPrimitives.ReadInt64LittleEndian(bytes[offset..]), TimeSpan.Zero);

			return new CachedFile(content, realSize, mimeType, lastModified, compression);
		}
	}
}
