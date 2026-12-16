using SimpleCDN.Configuration;
using SimpleCDN.Services.Implementations;
using SimpleCDN.Tests.Mocks;
using System.Text;

namespace SimpleCDN.Tests.Unit;

[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class IndexSecurityTests
{
	private string _root = null!;

	[SetUp]
	public void Setup()
	{
		_root = Path.Combine(Path.GetTempPath(), "simplecdn-test-" + Guid.NewGuid());
		Directory.CreateDirectory(_root);
	}

	[TearDown]
	public void TearDown() => Directory.Delete(_root, true);

	private static string GenerateIndex(string absolutePath, string rootRelativePath)
	{
		var generator = new IndexGenerator(
			new OptionsMock<CDNConfiguration>(new()),
			new MockLogger<IndexGenerator>(),
			new MockCDNContext());

		return Encoding.UTF8.GetString(generator.GenerateIndex(absolutePath, rootRelativePath)!);
	}

	[Test]
	public void FileName_IsEncoded()
	{
		// characters that are valid in file names on every OS, but meaningful in HTML and URLs
		File.Create(Path.Combine(_root, "a&b #1'.txt")).Dispose();

		var html = GenerateIndex(_root, "/");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(html, Does.Contain(">a&amp;b #1&#39;.txt</a>"));
			Assert.That(html, Does.Contain("href=\"./a%26b%20%231%27.txt\""));
		}
	}

	[Test]
	public void ScriptInFileName_IsNotRendered()
	{
		Assume.That(OperatingSystem.IsWindows(), Is.False, "Windows doesn't allow < and > in file names");

		File.Create(Path.Combine(_root, "<img src=x onerror=alert(1)>.txt")).Dispose();

		var html = GenerateIndex(_root, "/");

		Assert.That(html, Does.Not.Contain("<img src=x"));
	}

	[Test]
	public void DirectoryPath_IsEncoded()
	{
		var html = GenerateIndex(_root, "<script>alert(1)</script>/");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(html, Does.Not.Contain("<script>"));
			Assert.That(html, Does.Contain("&lt;script&gt;"));
		}
	}

	[TestCase("data", "data/file.txt", true)]
	[TestCase("data", "data", true)]
	[TestCase("data", "data/sub/../file.txt", true)]
	[TestCase("data", "data/../file.txt", false)]
	[TestCase("data", "data-other/file.txt", false)]
	public void IsWithinDataRoot(string root, string path, bool expected)
	{
		var baseDirectory = Path.GetTempPath();

		Assert.That(CDNLoader.IsWithinDataRoot(Path.Combine(baseDirectory, root), Path.Combine(baseDirectory, path)), Is.EqualTo(expected));
	}
}
