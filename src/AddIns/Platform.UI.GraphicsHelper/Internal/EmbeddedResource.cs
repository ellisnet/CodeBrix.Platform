using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// An embedded resource by its assembly and its full name, and the lookups that find one by a relative path. They work on the
/// assembly's list of resource names; none of them opens a resource to see whether it is there.
/// </summary>
/// <param name="Assembly">The assembly.</param>
/// <param name="Name">The resource's name.</param>
internal sealed record EmbeddedResource(Assembly Assembly, string Name)
{
	private const int MostCandidates = 20;

	// Read once per assembly, which cannot change once it is loaded. The table does not keep an unloadable assembly alive.
	private static readonly ConditionalWeakTable<Assembly, string[]> NamesByAssembly = new();

	/// <summary>The name of the assembly.</summary>
	internal string AssemblyName => Assembly.GetName().Name;

	/// <summary>Whether the assembly has the resource.</summary>
	internal bool Exists => Array.IndexOf(GetNames(Assembly), Name) >= 0;

	/// <summary>The names of an assembly's resources.</summary>
	/// <param name="assembly">The assembly.</param>
	/// <returns>The names, always the same array.</returns>
	internal static string[] GetNames(Assembly assembly) =>
		NamesByAssembly.GetValue(assembly, static key => key.GetManifestResourceNames());

	/// <summary>
	/// The resource a path names that is relative to this resource's folder: "beside" it. The folder is this name without its
	/// file name, which is taken to have one dot, in front of its extension: a resource name does not say more.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <returns>The resource, or null when there is none.</returns>
	internal EmbeddedResource FindBeside(RelativePath path)
	{
		var folder = Name.Split('.');
		var depth = folder.Length - 2 - path.LevelsUp;
		if (depth < 0)
		{
			return null;
		}

		var beside = new EmbeddedResource(Assembly, string.Join('.', folder[..depth].Append(path.ToResourceNameEnd())));
		return beside.Exists ? beside : null;
	}

	/// <summary>The resources of an assembly whose names end with a path.</summary>
	/// <param name="assembly">The assembly.</param>
	/// <param name="path">The path.</param>
	/// <returns>The resources: none, one, or several.</returns>
	internal static EmbeddedResource[] FindByEnd(Assembly assembly, RelativePath path) =>
		path.LevelsUp > 0
			? []
			: GetNames(assembly).Select(name => new EmbeddedResource(assembly, name)).Where(resource => resource.EndsWith(path)).ToArray();

	/// <summary>Whether the resource's name is a path's, or ends with it.</summary>
	/// <param name="path">The path.</param>
	/// <returns>True when it does.</returns>
	internal bool EndsWith(RelativePath path)
	{
		var end = path.ToResourceNameEnd();
		return Name.EndsWith(end, StringComparison.Ordinal) && (Name.Length == end.Length || Name[Name.Length - end.Length - 1] == '.');
	}

	/// <summary>Opens the resource.</summary>
	/// <returns>The stream.</returns>
	/// <exception cref="FileNotFoundException">The assembly has no such resource.</exception>
	internal Stream Open() => Assembly.GetManifestResourceStream(Name)
		?? throw new FileNotFoundException($"The assembly '{AssemblyName}' has no embedded resource named '{Name}'. {DescribeCandidates(Assembly, Name)}", Name);

	/// <summary>
	/// For the message about a resource that was not found: the names the assembly has with the same file name, else those with
	/// the same extension, else all of them; not more than a message can hold.
	/// </summary>
	/// <param name="assembly">The assembly that was searched.</param>
	/// <param name="wanted">The name, or the end of it, that was looked for.</param>
	/// <returns>A sentence.</returns>
	internal static string DescribeCandidates(Assembly assembly, string wanted)
	{
		var names = GetNames(assembly);
		if (names.Length == 0)
		{
			return "It has no embedded resources at all.";
		}

		var parts = wanted.Split('.');
		foreach (var end in new[] { string.Join('.', parts.TakeLast(2)), "." + parts[^1] })
		{
			var candidates = Array.FindAll(names, name => name.EndsWith(end, StringComparison.OrdinalIgnoreCase));
			if (candidates.Length > 0)
			{
				return "Candidates: " + List(candidates);
			}
		}

		return "Its resources: " + List(names);
	}

	/// <summary>Resource names for a message.</summary>
	/// <param name="names">The names.</param>
	/// <returns>The names, and how many were left out.</returns>
	internal static string List(string[] names) =>
		string.Join(", ", names.Take(MostCandidates)) + (names.Length > MostCandidates ? $" and {names.Length - MostCandidates} more." : ".");
}
