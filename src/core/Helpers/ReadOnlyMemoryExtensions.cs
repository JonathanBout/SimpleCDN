using System.Runtime.InteropServices;

namespace SimpleCDN.Helpers
{
	internal static class ReadOnlyMemoryExtensions
	{
		/// <summary>
		/// Gets the contents of <paramref name="memory"/> as an array: the underlying array itself when the memory
		/// covers all of it, otherwise a copy.
		/// </summary>
		public static byte[] AsArray(this ReadOnlyMemory<byte> memory)
		{
			if (MemoryMarshal.TryGetArray(memory, out ArraySegment<byte> segment)
				&& segment.Array is byte[] array
				&& segment.Offset == 0
				&& segment.Count == array.Length)
			{
				return array;
			}

			return memory.ToArray();
		}
	}
}
