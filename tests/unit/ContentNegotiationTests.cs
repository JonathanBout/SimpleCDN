using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using SimpleCDN.Endpoints;
using SimpleCDN.Helpers;

namespace SimpleCDN.Tests.Unit;

public class ContentNegotiationTests
{
	private static IList<StringWithQualityHeaderValue> Encodings(string header)
		=> StringWithQualityHeaderValue.ParseList([header]);

	private static IList<MediaTypeHeaderValue> MediaTypes(string header)
		=> MediaTypeHeaderValue.ParseList([header]);

	[TestCase("br;q=1.0, gzip;q=0.8", "br")]
	[TestCase("gzip;q=0.8, br;q=1.0", "br")]
	[TestCase("br;q=0.5, gzip", "gzip")]
	[TestCase("gzip, deflate;q=0", "gzip")]
	[TestCase("*;q=0.5, gzip", "gzip")]
	[TestCase("x-unknown, gzip", "gzip")]
	[TestCase("gzip;q=0, br;q=0, deflate;q=0", "")]
	[TestCase("identity", "")]
	[TestCase("", "")]
	public void SelectEncoding(string header, string expected)
	{
		Assert.That(ContentNegotiation.SelectEncoding(Encodings(header)).HttpName, Is.EqualTo(expected));
	}

	[TestCase("gzip, deflate, br, zstd")]
	[TestCase("*")]
	public void SelectEncoding_PicksBestOfEqualWeight(string header)
	{
#if NET11_0_OR_GREATER
		const string expected = "zstd";
#else
		const string expected = "br";
#endif
		Assert.That(ContentNegotiation.SelectEncoding(Encodings(header)).HttpName, Is.EqualTo(expected));
	}

	[Test]
	public void SelectEncoding_WildcardDoesNotOverrideExplicitRefusal()
	{
		CompressionAlgorithm selected = ContentNegotiation.SelectEncoding(Encodings("br;q=0, *"));

		Assert.That(selected, Is.Not.EqualTo(CompressionAlgorithm.Brotli).And.Not.EqualTo(CompressionAlgorithm.None));
	}

	[TestCase("br;q=0.9", "br", true)]
	[TestCase("gzip;q=0", "gzip", false)]
	[TestCase("gzip", "br", false)]
	[TestCase("*", "br", true)]
	[TestCase("", "gzip", false)]
	public void Accepts(string header, string encoding, bool expected)
	{
		Assert.That(ContentNegotiation.Accepts(Encodings(header), CompressionAlgorithm.FromName(encoding)), Is.EqualTo(expected));
	}

	[Test]
	public void Accepts_Identity_Always()
	{
		Assert.That(ContentNegotiation.Accepts(Encodings("gzip;q=0"), CompressionAlgorithm.None), Is.True);
	}

	[TestCase("", "image/png", true)]
	[TestCase("image/*", "image/png", true)]
	[TestCase("text/*", "image/png", false)]
	[TestCase("*/*;q=0.1", "image/png", true)]
	[TestCase("text/plain;q=0, */*", "text/plain", false)]
	[TestCase("text/plain;q=0, */*", "text/html", true)]
	[TestCase("text/html, application/xml, application/json;q=0.1", "application/json", true)]
	[TestCase("application/json", "text/plain", false)]
	public void AcceptsMediaType(string header, string mediaType, bool expected)
	{
		Assert.That(ContentNegotiation.AcceptsMediaType(MediaTypes(header), mediaType), Is.EqualTo(expected));
	}

	[TestCase("", "/dir", "dir", "dir/", "/dir/")]
	[TestCase("", "/a/b", "a/b", "a/b/", "/a/b/")]
	[TestCase("/app", "/dir", "dir", "dir/", "/app/dir/")]
	[TestCase("", "/cdn/cdn", "cdn", "cdn/", "/cdn/cdn/")]
	[TestCase("", "//evil.example", "evil.example", "evil.example/", "/evil.example/")]
	[TestCase("", "/a/./b", "a/./b", "a/b/", "/a/b/")]
	public void RedirectDestination(string pathBase, string path, string route, string destination, string expected)
	{
		var context = new DefaultHttpContext();
		context.Request.PathBase = pathBase;
		context.Request.Path = path;

		Assert.That(CDNEndpoints.GetRedirectDestination(context.Request, route, destination), Is.EqualTo(expected));
	}
}
