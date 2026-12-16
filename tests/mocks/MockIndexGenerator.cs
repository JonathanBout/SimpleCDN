using SimpleCDN.Services;
using System.Text;

namespace SimpleCDN.Tests.Mocks
{
	public class MockIndexGenerator : IIndexGenerator
	{
		public int GenerateIndexCalls { get; private set; }
		public int GenerateIndexJsonCalls { get; private set; }

		public byte[]? GenerateIndex(string absolutePath, string rootRelativePath)
		{
			GenerateIndexCalls++;
			return Encoding.UTF8.GetBytes("Mock index");
		}

		public byte[]? GenerateIndexJson(string absolutePath, string requestPathString)
		{
			GenerateIndexJsonCalls++;
			return Encoding.UTF8.GetBytes("""{ "items": [], "name": "directory", "lastModified": "never" }""");
		}
	}
}
