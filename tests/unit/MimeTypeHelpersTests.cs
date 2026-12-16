using SimpleCDN.Helpers;
using System.Net.Mime;

namespace SimpleCDN.Tests.Unit
{
	public class MimeTypeHelpersTests
	{
		[Test]
		public void MimeTypeFromFileName_Unknown()
		{
			ReadOnlySpan<char> name = "file.unknown";
			MimeType result = MimeTypeHelpers.MimeTypeFromFileName(name);
			Assert.That(result, Is.EqualTo(MimeType.Unknown));
		}

		[Test]
		[TestCase("file.html", MimeType.HTML)]
		[TestCase("file.htm", MimeType.HTML)]
		[TestCase("file.txt", MimeType.Plain)]
		[TestCase("file.json", MimeType.JSON)]
		[TestCase("file.md", MimeType.Markdown)]
		[TestCase("file.png", MimeType.PNG)]
		[TestCase("file.jpeg", MimeType.JPEG)]
		[TestCase("file.jpg", MimeType.JPEG)]
		[TestCase("file.gif", MimeType.GIF)]
		[TestCase("file.woff", MimeType.Woff)]
		[TestCase("file.woff2", MimeType.Woff2)]
		[TestCase("file.ttf", MimeType.TTF)]
		[TestCase("file.otf", MimeType.OTF)]
		[TestCase("file.css", MimeType.CSS)]
		[TestCase("file.eot", MimeType.EOT)]
		[TestCase("file.svg", MimeType.SVG)]
		[TestCase("file.webp", MimeType.WebP)]
		[TestCase("file.ico", MimeType.ICO)]
		[TestCase("app.js", MimeType.JavaScript)]
		[TestCase("module.mjs", MimeType.JavaScript)]
		[TestCase("APP.JS", MimeType.JavaScript)]
		[TestCase("feed.xml", MimeType.XML)]
		[TestCase("doc.pdf", MimeType.PDF)]
		[TestCase("lib.wasm", MimeType.WASM)]
		[TestCase("photo.avif", MimeType.AVIF)]
		[TestCase("video.mp4", MimeType.MP4)]
		[TestCase("video.webm", MimeType.WebM)]
		[TestCase("song.mp3", MimeType.MP3)]
		[TestCase("archive.zip", MimeType.ZIP)]
		[TestCase("data.csv", MimeType.CSV)]
		[TestCase("config.yml", MimeType.YAML)]
		[TestCase("site.webmanifest", MimeType.WebManifest)]
		[TestCase("app.js.map", MimeType.SourceMap)]
		public void MimeTypeFromFileName_Known(string filename, MimeType expected)
		{
			ReadOnlySpan<char> name = filename;
			MimeType result = MimeTypeHelpers.MimeTypeFromFileName(name);
			Assert.That(result, Is.EqualTo(expected));
		}

		[Test]
		[TestCase(MimeType.HTML, MediaTypeNames.Text.Html)]
		[TestCase(MimeType.CSS, MediaTypeNames.Text.Css)]
		[TestCase(MimeType.Plain, MediaTypeNames.Text.Plain)]
		[TestCase(MimeType.JSON, MediaTypeNames.Application.Json)]
		[TestCase(MimeType.Markdown, MediaTypeNames.Text.Markdown)]
		[TestCase(MimeType.PNG, MediaTypeNames.Image.Png)]
		[TestCase(MimeType.JPEG, MediaTypeNames.Image.Jpeg)]
		[TestCase(MimeType.SVG, MediaTypeNames.Image.Svg)]
		[TestCase(MimeType.WebP, MediaTypeNames.Image.Webp)]
		[TestCase(MimeType.GIF, MediaTypeNames.Image.Gif)]
		[TestCase(MimeType.Woff, MediaTypeNames.Font.Woff)]
		[TestCase(MimeType.Woff2, MediaTypeNames.Font.Woff2)]
		[TestCase(MimeType.TTF, MediaTypeNames.Font.Ttf)]
		[TestCase(MimeType.OTF, MediaTypeNames.Font.Otf)]
		[TestCase(MimeType.EOT, "application/vnd.ms-fontobject")]
		[TestCase(MimeType.ICO, MediaTypeNames.Image.Icon)]
		[TestCase(MimeType.JavaScript, "text/javascript")]
		[TestCase(MimeType.XML, "application/xml")]
		[TestCase(MimeType.PDF, "application/pdf")]
		[TestCase(MimeType.WASM, "application/wasm")]
		[TestCase(MimeType.AVIF, "image/avif")]
		[TestCase(MimeType.BMP, "image/bmp")]
		[TestCase(MimeType.MP4, "video/mp4")]
		[TestCase(MimeType.MP3, "audio/mpeg")]
		[TestCase(MimeType.ZIP, "application/zip")]
		[TestCase(MimeType.CSV, "text/csv")]
		[TestCase(MimeType.YAML, "application/yaml")]
		[TestCase(MimeType.WebManifest, "application/manifest+json")]
		[TestCase(MimeType.SourceMap, "application/json")]
		[TestCase(MimeType.Unknown, MediaTypeNames.Application.Octet)]
		public void ToContentTypeString(MimeType mimeType, string expected)
		{
			string result = mimeType.ToContentTypeString();
			Assert.That(result, Is.EqualTo(expected));
		}

		// the numeric values are stored in (shared) cache entries, so they must never change
		[TestCase(MimeType.HTML, 0u)]
		[TestCase(MimeType.ICO, 9u)]
		[TestCase(MimeType.JSON, 15u)]
		[TestCase(MimeType.Unknown, 16u)]
		[TestCase(MimeType.JavaScript, 17u)]
		public void NumericValues_AreStable(MimeType mimeType, uint expected)
		{
			Assert.That((uint)mimeType, Is.EqualTo(expected));
		}
	}
}
