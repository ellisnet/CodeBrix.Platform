using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using CodeBrix.Platform.Helpers;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// A .gltfjson file: the optional JSON file that names a glTF model and its side files among embedded resources. It is read,
/// and every entry is resolved to exactly one resource, when it is created.
/// </summary>
/// <remarks>
/// <code>
/// { "assembly": "MyApp.Assets",                                     optional: the one assembly that is searched
///   "model": "chest.gltf",
///   "files": { "textures/colormap.png": "shared/colormap.png" },    the path the .gltf uses, and the entry it means
///   "fileList": [ "chest.bin", "embedded://Other/Other.wood.png" ] } entries, matched to the .gltf's paths by their ends
/// </code>
/// An entry is an <c>embedded://</c> URI or a relative path; a bare name is always a relative path. A relative path is relative
/// to the file's own folder; when <c>assembly</c> is given it is the end of a resource name of that assembly. Nothing is taken
/// from an assembly the file does not name, and nothing is guessed: no match, or more than one, is an error.
/// </remarks>
internal sealed class GltfJsonFile
{
	private readonly string _name;
	private readonly EmbeddedResource _self;
	private readonly Assembly _assembly;
	private readonly Dictionary<RelativePath, EmbeddedResource> _files = new();
	private readonly List<EmbeddedResource> _fileList = new();
	private readonly bool _namesFiles;

	/// <summary>Reads the file.</summary>
	/// <param name="content">Its content.</param>
	/// <param name="source">Its URI.</param>
	/// <exception cref="InvalidDataException">It cannot be read, or an entry matches no resource or several.</exception>
	internal GltfJsonFile(ReadOnlyMemory<byte> content, Uri source)
	{
		_name = source.ToString();
		_self = EmbeddedResourceScheme.IsResourceUri(source) ? AssetUri.GetEmbeddedResource(source) : null;

		try
		{
			using var document = JsonDocument.Parse(ModelPackage.WithoutByteOrderMark(content), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
			var root = document.RootElement;
			if (root.ValueKind != JsonValueKind.Object)
			{
				throw Error("it is not a JSON object");
			}

			if (GetString(root, "assembly") is { } assembly && !string.IsNullOrWhiteSpace(assembly))
			{
				_assembly = FindAssembly(assembly.Trim(), "the field 'assembly'");
			}

			Model = Resolve(GetString(root, "model") ?? throw Error("it has no 'model'"), "the 'model'");

			if (root.TryGetProperty("files", out var files) && files.ValueKind != JsonValueKind.Null)
			{
				_namesFiles = true;
				foreach (var file in Expect(files, JsonValueKind.Object, "'files'").EnumerateObject())
				{
					var path = RelativePath.Parse(Uri.UnescapeDataString(file.Name)) ?? throw Error($"the path '{file.Name}' in 'files' is not a relative path to a file");
					if (!_files.TryAdd(path, Resolve(Text(file.Value, $"the entry of '{file.Name}' in 'files'"), $"the entry of '{file.Name}' in 'files'")))
					{
						throw Error($"'files' names the path '{path}' more than once");
					}
				}
			}

			if (root.TryGetProperty("fileList", out var fileList) && fileList.ValueKind != JsonValueKind.Null)
			{
				_namesFiles = true;
				foreach (var file in Expect(fileList, JsonValueKind.Array, "'fileList'").EnumerateArray())
				{
					var entry = Resolve(Text(file, "an entry of 'fileList'"), "an entry of 'fileList'");
					if (!_fileList.Contains(entry))
					{
						_fileList.Add(entry);
					}
				}
			}
		}
		catch (JsonException e)
		{
			throw new InvalidDataException($"The model list [{_name}] could not be read: {e.Message}", e);
		}
	}

	/// <summary>The model.</summary>
	internal EmbeddedResource Model { get; }

	/// <summary>Finds a side file of the model.</summary>
	/// <param name="path">The path the .gltf uses.</param>
	/// <returns>The resource.</returns>
	/// <exception cref="InvalidDataException">The file names none for the path, or more than one.</exception>
	internal EmbeddedResource FindSideFile(RelativePath path)
	{
		if (_files.TryGetValue(path, out var file))
		{
			return file;
		}

		if (!_namesFiles)
		{
			// A file that names only the model: the side files are beside the model, as without a .gltfjson.
			return Model.FindBeside(path)
				?? throw Error($"it lists no files, and the file '{path}' of the model is not beside the model in the assembly '{Model.AssemblyName}'. {EmbeddedResource.DescribeCandidates(Model.Assembly, path.ToResourceNameEnd())}");
		}

		var matches = path.LevelsUp > 0 ? [] : _fileList.Where(entry => entry.EndsWith(path)).ToArray();
		return matches.Length switch
		{
			1 => matches[0],
			0 => throw Error($"the model uses the file '{path}', which neither 'files' nor 'fileList' names. The entries of 'fileList' are: {(_fileList.Count == 0 ? "none." : EmbeddedResource.List(_fileList.Select(Describe).ToArray()))}"),
			_ => throw Error($"the model uses the file '{path}', which {matches.Length} entries of 'fileList' match: {EmbeddedResource.List(matches.Select(Describe).ToArray())} Name the right one in 'files'."),
		};

		static string Describe(EmbeddedResource resource) => $"{resource.Name} (assembly '{resource.AssemblyName}')";
	}

	private EmbeddedResource Resolve(string entry, string what)
	{
		if (Uri.TryCreate(entry, UriKind.Absolute, out var uri) && EmbeddedResourceScheme.IsResourceUri(uri))
		{
			EmbeddedResource named;
			try
			{
				named = AssetUri.GetEmbeddedResource(uri);
			}
			catch (FileNotFoundException e)
			{
				throw Error($"{what}, '{entry}', names an assembly that is not there. {e.Message}", e);
			}

			return named.Exists
				? named
				: throw Error($"{what}, '{entry}', matches no embedded resource of the assembly '{named.AssemblyName}'. {EmbeddedResource.DescribeCandidates(named.Assembly, named.Name)}");
		}

		var path = RelativePath.Parse(entry)
			?? throw Error($"{what}, '{entry}', is neither an embedded:// URI nor a relative path to a file");

		if (_assembly is null)
		{
			if (_self is null)
			{
				throw Error($"{what}, '{entry}', is a relative path, and no assembly is named: the file itself is not an embedded resource, so it needs the field 'assembly'");
			}

			return _self.FindBeside(path)
				?? throw Error($"{what}, '{entry}', matches no embedded resource beside the file in the assembly '{_self.AssemblyName}'. {EmbeddedResource.DescribeCandidates(_self.Assembly, path.ToResourceNameEnd())}");
		}

		var matches = EmbeddedResource.FindByEnd(_assembly, path);
		return matches.Length switch
		{
			1 => matches[0],
			0 => throw Error($"{what}, '{entry}', matches no embedded resource of the assembly '{_assembly.GetName().Name}'. {EmbeddedResource.DescribeCandidates(_assembly, path.ToResourceNameEnd())}"),
			_ => throw Error($"{what}, '{entry}', matches {matches.Length} embedded resources of the assembly '{_assembly.GetName().Name}': {EmbeddedResource.List(matches.Select(static match => match.Name).ToArray())} Write more of the path, or an embedded:// URI."),
		};
	}

	private Assembly FindAssembly(string name, string what)
	{
		try
		{
			return AssetUri.FindAssembly(name);
		}
		catch (FileNotFoundException e)
		{
			throw Error($"{what} names an assembly that is not there. {e.Message}", e);
		}
	}

	private string GetString(JsonElement root, string property) =>
		root.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null ? Text(value, $"'{property}'") : null;

	private string Text(JsonElement value, string what) => Expect(value, JsonValueKind.String, what).GetString();

	private JsonElement Expect(JsonElement value, JsonValueKind kind, string what) =>
		value.ValueKind == kind ? value : throw Error($"{what} must be a JSON {kind.ToString().ToLowerInvariant()}, not a {value.ValueKind.ToString().ToLowerInvariant()}");

	private InvalidDataException Error(string what, Exception inner = null) => new($"The model list [{_name}] is not usable: {what}", inner);
}
