using System.Net.Mime;

namespace SimpleCDN.Helpers
{
	internal static class MimeTypeHelpers
	{
		public static MimeType MimeTypeFromFileName(ReadOnlySpan<char> name)
		{
			ReadOnlySpan<char> extension = name[(name.LastIndexOf('.') + 1)..];

			return extension.ToString().ToLower() switch
			{
				"html" or "htm" => MimeType.HTML,
				"txt" => MimeType.Plain,
				"md" => MimeType.Markdown,
				"png" => MimeType.PNG,
				"json" => MimeType.JSON,
				"jpeg" or "jpg" => MimeType.JPEG,
				"gif" => MimeType.GIF,
				"woff" => MimeType.Woff,
				"woff2" => MimeType.Woff2,
				"ttf" => MimeType.TTF,
				"otf" => MimeType.OTF,
				"css" => MimeType.CSS,
				"eot" => MimeType.EOT,
				"svg" => MimeType.SVG,
				"webp" => MimeType.WebP,
				"ico" => MimeType.ICO,
				"js" or "mjs" or "cjs" => MimeType.JavaScript,
				"xml" => MimeType.XML,
				"pdf" => MimeType.PDF,
				"wasm" => MimeType.WASM,
				"avif" => MimeType.AVIF,
				"bmp" => MimeType.BMP,
				"mp4" or "m4v" => MimeType.MP4,
				"webm" => MimeType.WebM,
				"mp3" => MimeType.MP3,
				"ogg" or "oga" or "opus" => MimeType.OGG,
				"wav" => MimeType.WAV,
				"flac" => MimeType.FLAC,
				"zip" => MimeType.ZIP,
				"csv" => MimeType.CSV,
				"yaml" or "yml" => MimeType.YAML,
				"webmanifest" => MimeType.WebManifest,
				"map" => MimeType.SourceMap,
				_ => MimeType.Unknown
			};
		}

		/// <summary>
		/// Whether compressing content of this type is worthwhile. Formats that are already compressed
		/// (most images, woff fonts, audio, video, archives, PDF) barely shrink, so compressing them only costs CPU time.
		/// </summary>
		public static bool IsCompressible(this MimeType type)
		{
			return type switch
			{
				MimeType.PNG or MimeType.JPEG or MimeType.GIF or MimeType.WebP or MimeType.AVIF
				or MimeType.Woff or MimeType.Woff2
				or MimeType.MP4 or MimeType.WebM or MimeType.MP3 or MimeType.OGG or MimeType.FLAC or MimeType.WAV
				or MimeType.ZIP or MimeType.PDF => false,
				// text formats, SVG, ICO/BMP, uncompressed fonts, WASM, and unknown types
				// (the compressors still skip data that doesn't get smaller)
				_ => true
			};
		}

		public static string ToContentTypeString(this MimeType type)
		{
			return type switch
			{
				MimeType.HTML => MediaTypeNames.Text.Html,
				MimeType.CSS => MediaTypeNames.Text.Css,
				MimeType.Plain => MediaTypeNames.Text.Plain,
				MimeType.JSON => MediaTypeNames.Application.Json,
				MimeType.PNG => MediaTypeNames.Image.Png,
				MimeType.JPEG => MediaTypeNames.Image.Jpeg,
				MimeType.SVG => MediaTypeNames.Image.Svg,
				MimeType.WebP => MediaTypeNames.Image.Webp,
				MimeType.GIF => MediaTypeNames.Image.Gif,
				MimeType.Woff => MediaTypeNames.Font.Woff,
				MimeType.Woff2 => MediaTypeNames.Font.Woff2,
				MimeType.TTF => MediaTypeNames.Font.Ttf,
				MimeType.OTF => MediaTypeNames.Font.Otf,
				MimeType.EOT => "application/vnd.ms-fontobject",
				MimeType.ICO => MediaTypeNames.Image.Icon,
				MimeType.Markdown => MediaTypeNames.Text.Markdown,
				// RFC 9239: text/javascript is the one correct type; browsers require a JavaScript type for ES modules
				MimeType.JavaScript => MediaTypeNames.Text.JavaScript,
				MimeType.XML => MediaTypeNames.Application.Xml,
				MimeType.PDF => MediaTypeNames.Application.Pdf,
				// browsers require this exact type for WebAssembly.instantiateStreaming
				MimeType.WASM => "application/wasm",
				MimeType.AVIF => MediaTypeNames.Image.Avif,
				MimeType.BMP => MediaTypeNames.Image.Bmp,
				MimeType.MP4 => "video/mp4",
				MimeType.WebM => "video/webm",
				MimeType.MP3 => "audio/mpeg",
				MimeType.OGG => "audio/ogg",
				MimeType.WAV => "audio/wav",
				MimeType.FLAC => "audio/flac",
				MimeType.ZIP => MediaTypeNames.Application.Zip,
				MimeType.CSV => MediaTypeNames.Text.Csv,
				MimeType.YAML => MediaTypeNames.Application.Yaml,
				MimeType.WebManifest => "application/manifest+json",
				MimeType.SourceMap => MediaTypeNames.Application.Json,
				_ => MediaTypeNames.Application.Octet,
			};
		}
	}
}
