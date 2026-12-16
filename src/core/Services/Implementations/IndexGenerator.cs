using Microsoft.Extensions.Options;
using SimpleCDN.Configuration;
using SimpleCDN.Helpers;
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Web;
using System.Xml.Linq;

namespace SimpleCDN.Services.Implementations
{

	internal class IndexGenerator(IOptionsMonitor<CDNConfiguration> options, ILogger<IndexGenerator> logger, ICDNContext context) : IIndexGenerator
	{
		internal record JsonIndexItemModel(string Name, DateTimeOffset LastModified, long? Size, bool IsDirectory);
		internal record JsonIndexModel(IList<JsonIndexItemModel> Items, string Name, DateTimeOffset LastModified);

		const string ROBOTS_META = "<meta name=\"robots\" content=\"noindex, nofollow\">";

		private readonly IOptionsMonitor<CDNConfiguration> _options = options;
		private readonly ILogger<IndexGenerator> _logger = logger;
		private readonly ICDNContext _context = context;

		private static readonly EnumerationOptions _enumerationOptions = new()
		{
			IgnoreInaccessible = true,
			ReturnSpecialDirectories = false,
			RecurseSubdirectories = false
		};

		public byte[]? GenerateIndex(string absolutePath, string rootRelativePath)
		{
			if (!Directory.Exists(absolutePath))
				return null;

			var directory = new DirectoryInfo(absolutePath);

			var robotsMeta = _options.CurrentValue.BlockRobots ? ROBOTS_META : string.Empty;

			// if the path is a single slash, we want to remove it
			// to show "Index of /" instead of "Index of //"
			if (rootRelativePath is "/")
			{
				rootRelativePath = "";
			}

			// directory names end up in the page, so they must be encoded like any other untrusted input
			var encodedPath = HttpUtility.HtmlEncode(rootRelativePath);

			var index = new StringBuilder();
			index.Append(
				$$"""
				<!DOCTYPE html>
				<html lang="en">
				<head>
					<meta charset="utf-8">
					{{robotsMeta}}
					<link rel="icon" href="{{_context.GetSystemFilePath("logo.svg")}}" />
					<meta name="viewport" content="width=device-width, height=device-height, initial-scale=1.0, minimum-scale=1.0">
					<meta name="description" content="Index of /{{HttpUtility.HtmlAttributeEncode(_options.CurrentValue.PageTitle)}}">
					<link rel="stylesheet" href="{{_context.GetSystemFilePath("styles.css")}}">
					<title>{{HttpUtility.HtmlEncode(_options.CurrentValue.PageTitle)}} &middot; Index of /{{encodedPath}}</title>
				</head>
				<body>
				<header>
					<h1>Index of /{{encodedPath.Replace("/", "<wbr>/")}}</h1>
				</header>
				<main>
					<table>
						<thead><tr>
							<th class="col-icon"></th>
							<th class="col-name">Name</th>
							<th class="col-size">Size</th>
							<th class="col-date">Last Change (UTC)</th>
						</tr></thead>
						<tbody>
				""");

			if (rootRelativePath is not "/" and not "" && directory.Parent is DirectoryInfo parent)
			{
				AppendRow(index, "..", "Parent Directory", "parent.svg", -1, parent.LastWriteTimeUtc);
			}

			int rowsAdded = 0;

			try
			{
				rowsAdded += AppendDirectories(index, directory);

				rowsAdded += AppendFiles(index, directory);
			} catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
			{
				_logger.LogError(ex, "Access denied to publicly available directory {directory} while generating an index", directory.FullName.ForLog());
			}

			if (rowsAdded == 0)
			{
				index.Append("<tr><td colspan=\"4\">No files or directories to show</td></tr>");
			}

			index.AppendFormat("</tbody></table></main><footer>{0}</footer></body></html>", _options.CurrentValue.Footer);

			return Encoding.UTF8.GetBytes(index.ToString());
		}

		private int AppendDirectories(StringBuilder sb, DirectoryInfo directory)
		{
			int rowsAdded = 0;
			foreach (DirectoryInfo subDirectory in directory.EnumerateDirectories("*", _enumerationOptions))
			{
				var name = subDirectory.Name;

				if (name.StartsWith('.') && !_options.CurrentValue.ShowDotFiles)
					continue;

				AppendRow(sb, Uri.EscapeDataString(name) + "/", name, "folder.svg", -1, subDirectory.LastWriteTimeUtc);
				rowsAdded++;
			}
			return rowsAdded;
		}

		private int AppendFiles(StringBuilder sb, DirectoryInfo directory)
		{
			int rowsAdded = 0;
			foreach (FileInfo file in directory.EnumerateFiles("*", _enumerationOptions))
			{
				var name = file.Name;

				if (name.StartsWith('.') && !_options.CurrentValue.ShowDotFiles)
					continue;

				AppendRow(sb, Uri.EscapeDataString(name), name, "file.svg", file.Length, file.LastWriteTimeUtc);
				rowsAdded++;
			}

			return rowsAdded;
		}

		// href: the link target, relative to the current directory. Must already be URL-encoded.
		// name: the text to show. Will be HTML-encoded here.
		private void AppendRow(StringBuilder index, string href, string name, string iconName, long size, DateTimeOffset lastModified)
		{
			var iconPath = _context.GetSystemFilePath(iconName);

			index.Append("<tr>");
			index.AppendFormat("""<td class="col-icon"><img src="{0}" /></td>""", HttpUtility.HtmlAttributeEncode(iconPath));
			index.AppendFormat("""<td class="col-name"><a href="./{0}">{1}</a></td>""", HttpUtility.HtmlAttributeEncode(href), HttpUtility.HtmlEncode(name));
			index.AppendFormat("""<td class="col-size">{0}</td>""", size < 0 ? "-" : size.FormatByteCount());
			// invariant culture: otherwise the "/" separators follow the server's locale
			index.AppendFormat("""<td class="col-date">{0}</td>""", lastModified.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
			index.Append("</tr>");
		}

		public byte[]? GenerateIndexJson(string absolutePath, string requestPathString)
		{
			var info = new DirectoryInfo(absolutePath);
			if (!info.Exists)
			{
				return null;
			}

			DateTime lastModified = info.LastWriteTimeUtc;
			var directoryListing = new JsonIndexModel([], Path.GetDirectoryName(requestPathString) ?? "/", lastModified);
			foreach (FileSystemInfo item in info.GetFileSystemInfos().OrderBy(i => i.LastWriteTimeUtc).ThenBy(i => i is FileInfo))
			{
				if (item.Name.StartsWith('.') && !_options.CurrentValue.ShowDotFiles)
					continue;

				directoryListing.Items.Add(new JsonIndexItemModel(item.Name, item.LastWriteTimeUtc, (item as FileInfo)?.Length, item is DirectoryInfo));
			}

			return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(directoryListing, typeof(JsonIndexModel), SourceGenerationContext.Default));
		}
	}
}
