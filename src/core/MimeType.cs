namespace SimpleCDN
{
	/// <summary>
	/// Represents the mime types SimpleCDN supports. All other mime types are considered <see cref="Unknown"/> and will be served as application/octet-stream.
	/// </summary>
	public enum MimeType : uint
	{
		// text
		/// <summary>
		/// HTML text mime type.
		/// </summary>
		HTML,
		/// <summary>
		/// Plain text mime type.
		/// </summary>
		Plain,
		/// <summary>
		/// CSS text mime type.
		/// </summary>
		CSS,
		/// <summary>
		/// Markdown text mime type.
		/// </summary>
		Markdown,
		// image
		/// <summary>
		/// PNG image mime type.
		/// </summary>
		PNG,
		/// <summary>
		/// JPEG image mime type.
		/// </summary>
		JPEG,
		/// <summary>
		/// GIF image mime type.
		/// </summary>
		GIF,
		/// <summary>
		/// SVG image mime type.
		/// </summary>
		SVG,
		/// <summary>
		/// WebP image mime type.
		/// </summary>
		WebP,
		/// <summary>
		/// ICO image mime type.
		/// </summary>
		ICO,
		// font
		/// <summary>
		/// Woff font mime type.
		/// </summary>
		Woff,
		/// <summary>
		/// Woff2 font mime type.
		/// </summary>
		Woff2,
		/// <summary>
		/// TTF font mime type.
		/// </summary>
		TTF,
		/// <summary>
		/// OTF font mime type.
		/// </summary>
		OTF,
		/// <summary>
		/// EOT font mime type.
		/// </summary>
		EOT,
		// other
		/// <summary>
		/// JSON mime type.
		/// </summary>
		JSON,
		/// <summary>
		/// Unknown mime type.
		/// </summary>
		Unknown,

		// NOTE: the numeric values are stored in cache entries (also in shared caches like Redis),
		// so new members must always be added at the end, and existing members must never be reordered.

		/// <summary>
		/// JavaScript mime type (also used for ES modules).
		/// </summary>
		JavaScript,
		/// <summary>
		/// XML mime type.
		/// </summary>
		XML,
		/// <summary>
		/// PDF document mime type.
		/// </summary>
		PDF,
		/// <summary>
		/// WebAssembly mime type.
		/// </summary>
		WASM,
		/// <summary>
		/// AVIF image mime type.
		/// </summary>
		AVIF,
		/// <summary>
		/// BMP image mime type.
		/// </summary>
		BMP,
		/// <summary>
		/// MP4 video mime type.
		/// </summary>
		MP4,
		/// <summary>
		/// WebM video mime type.
		/// </summary>
		WebM,
		/// <summary>
		/// MP3 audio mime type.
		/// </summary>
		MP3,
		/// <summary>
		/// Ogg audio mime type.
		/// </summary>
		OGG,
		/// <summary>
		/// WAV audio mime type.
		/// </summary>
		WAV,
		/// <summary>
		/// FLAC audio mime type.
		/// </summary>
		FLAC,
		/// <summary>
		/// ZIP archive mime type.
		/// </summary>
		ZIP,
		/// <summary>
		/// CSV text mime type.
		/// </summary>
		CSV,
		/// <summary>
		/// YAML text mime type.
		/// </summary>
		YAML,
		/// <summary>
		/// Web app manifest mime type.
		/// </summary>
		WebManifest,
		/// <summary>
		/// Source map mime type. Source maps are JSON documents.
		/// </summary>
		SourceMap,
	}
}
