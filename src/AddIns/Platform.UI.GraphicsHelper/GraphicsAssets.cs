using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Graphics3D;
using CodeBrix.Platform.Helpers;
using CodeBrix.Platform.UI.Graphics.Internal;
using Windows.Storage;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// Opens the application's assets - models with their side files, pictures, fonts - by URI, the same way on every platform and
/// from both places an application keeps them: <c>embedded://AssemblyName/Resource.Name</c> is a resource compiled into an
/// assembly, <c>ms-appx:///path</c> is a file of the application package.
/// </summary>
/// <remarks>
/// <para>
/// In an <c>embedded://</c> URI a <c>.</c> as the assembly name is the application's own assembly, and the token
/// <c>(assembly)</c> in the resource name is the name of the assembly.
/// </para>
/// <para>
/// A .gltf usually has side files, and a .glb may have some. In a package they are found by the paths the model uses. Among
/// embedded resources they are found beside the model by the names the build gives them; where that is not enough, a .gltfjson
/// file names the model and its files.
/// </para>
/// <para>
/// Every method throws <see cref="NotSupportedException"/> for a URI of another scheme, and
/// <see cref="FileNotFoundException"/> when the asset is not there; for a resource the message names the assembly and the
/// candidates.
/// </para>
/// </remarks>
public static class GraphicsAssets
{
	/// <summary>Opens a package file. The tests replace it, to serve one as a platform does whose files are not on disk.</summary>
	internal static Func<Uri, CancellationToken, Task<Stream>> PackageFileOpener { get; set; } = OpenPackageFileAsync;

	/// <summary>Opens an asset.</summary>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A stream over the asset that can be read and can seek, at its beginning. The caller disposes it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
	/// <exception cref="NotSupportedException">The URI has another scheme.</exception>
	/// <exception cref="FileNotFoundException">The asset is not there.</exception>
	public static async Task<Stream> OpenAsync(Uri source, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(source);
		cancellationToken.ThrowIfCancellationRequested();
		var stream = AssetUri.IsEmbedded(source)
			? OpenEmbedded(source)
			: await PackageFileOpener(source, cancellationToken).ConfigureAwait(false);

		// The readers of models and pictures seek.
		return await AssetStreams.ToSeekableAsync(stream, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads an asset: for a font, which the libraries take as bytes (<c>Font.FromBytes</c>, <c>Fonts.RegisterFont</c>).</summary>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The whole content.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
	/// <exception cref="NotSupportedException">The URI has another scheme.</exception>
	/// <exception cref="FileNotFoundException">The asset is not there.</exception>
	public static async Task<byte[]> ReadAllBytesAsync(Uri source, CancellationToken cancellationToken = default)
	{
		using var stream = await OpenAsync(source, cancellationToken).ConfigureAwait(false);
		return await ReadAsync(stream, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Loads a model: a .glb or a .gltf, with its side files if it has any, or the model a .gltfjson names. A model of several
	/// files is packed into one in memory first, so a texture that several models share is loaded once for each.
	/// </summary>
	/// <remarks>
	/// Reading runs in the background. The model is put on the GPU where the call is awaited from: call it on the thread that
	/// uses <paramref name="graphics"/>, which for a view's built-in drivers is the user-interface thread.
	/// </remarks>
	/// <param name="graphics">The context that gets the model.</param>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI.</param>
	/// <param name="options">How the library loads it, or null for its defaults.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The model, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="graphics"/> or <paramref name="source"/> is null.</exception>
	/// <exception cref="NotSupportedException">The URI has another scheme.</exception>
	/// <exception cref="FileNotFoundException">The model or a side file is not there.</exception>
	/// <exception cref="InvalidDataException">The file is not a model the library reads, or a .gltfjson is not usable.</exception>
	public static async Task<Model> LoadModelAsync(GraphicsContext graphics, Uri source, ModelLoadOptions options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(graphics);
		ArgumentNullException.ThrowIfNull(source);

		// Awaited in the caller's context on purpose: the context belongs to the caller's thread.
		using var glb = await OpenModelAsGlbAsync(source, cancellationToken);
		cancellationToken.ThrowIfCancellationRequested();
		return graphics.LoadModel(glb, null, options ?? new ModelLoadOptions { Label = AssetUri.GetFileName(source) });
	}

	/// <summary>Loads a picture into a texture.</summary>
	/// <remarks>
	/// Reading runs in the background. The picture is decoded and put on the GPU where the call is awaited from: call it on the
	/// thread that uses <paramref name="graphics"/>.
	/// </remarks>
	/// <param name="graphics">The context that gets the texture.</param>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI.</param>
	/// <param name="options">How the library loads it, or null for its defaults.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The texture, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="graphics"/> or <paramref name="source"/> is null.</exception>
	/// <exception cref="NotSupportedException">The URI has another scheme.</exception>
	/// <exception cref="FileNotFoundException">The picture is not there.</exception>
	/// <exception cref="InvalidDataException">The file is not a picture the library reads.</exception>
	public static async Task<GpuTexture> LoadTextureAsync(GraphicsContext graphics, Uri source, TextureLoadOptions options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(graphics);
		ArgumentNullException.ThrowIfNull(source);

		// Awaited in the caller's context on purpose: the context belongs to the caller's thread.
		using var stream = await OpenAsync(source, cancellationToken);
		cancellationToken.ThrowIfCancellationRequested();
		return graphics.CreateTextureFromStream(stream, options);
	}

	/// <summary>
	/// Opens a model as one GLB: a .glb that has everything inside as it is; a model with side files, or the one a .gltfjson
	/// names, packed into one in memory.
	/// </summary>
	/// <param name="source">An <c>embedded://</c> or <c>ms-appx:///</c> URI.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The GLB, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
	/// <exception cref="NotSupportedException">The URI has another scheme.</exception>
	/// <exception cref="FileNotFoundException">The model or a side file is not there.</exception>
	/// <exception cref="InvalidDataException">The model cannot be read, or a .gltfjson is not usable: the message names the path,
	/// the candidates and the assembly that was searched.</exception>
	public static Task<Stream> OpenModelAsGlbAsync(Uri source, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(source);
		return Task.Run(OpenAsGlbAsync, cancellationToken);

		async Task<Stream> OpenAsGlbAsync()
		{
			var stream = await OpenAsync(source, cancellationToken).ConfigureAwait(false);
			if (AssetUri.IsModelList(source))
			{
				byte[] content;
				using (stream)
				{
					content = await ReadAsync(stream, cancellationToken).ConfigureAwait(false);
				}

				var list = new GltfJsonFile(content, source);
				return await ModelPackage.ToOneGlbAsync(list.Model.Open(), list.Model.Name, path => ReadAsync(list.FindSideFile(path), cancellationToken), cancellationToken).ConfigureAwait(false);
			}

			return await ModelPackage.ToOneGlbAsync(stream, AssetUri.GetFileName(source), AssetUri.IsEmbedded(source) ? ReadBesideAsync : ReadPackageSideFileAsync, cancellationToken).ConfigureAwait(false);
		}

		Task<byte[]> ReadBesideAsync(RelativePath path) => ReadAsync(FindBeside(AssetUri.GetEmbeddedResource(source), path), cancellationToken);

		async Task<byte[]> ReadPackageSideFileAsync(RelativePath path)
		{
			var file = AssetUri.ResolvePackageFile(source, path)
				?? throw new FileNotFoundException($"The model [{source}] uses the file '{path}', which is outside the application package.", path.ToString());
			try
			{
				return await ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
			}
			catch (FileNotFoundException e)
			{
				throw new FileNotFoundException($"The model [{source}] uses the file '{path}', which is not in the application package: {e.Message}", path.ToString(), e);
			}
		}
	}

	private static EmbeddedResource FindBeside(EmbeddedResource model, RelativePath path) => model.FindBeside(path)
		?? throw new FileNotFoundException(
			$"The model '{model.Name}' uses the file '{path}', and there is no such embedded resource beside it in the assembly '{model.AssemblyName}'. {EmbeddedResource.DescribeCandidates(model.Assembly, path.ToResourceNameEnd())} A .gltfjson file can say which resource it is.",
			path.ToString());

	private static Stream OpenEmbedded(Uri source)
	{
		try
		{
			return EmbeddedResourceScheme.OpenRead(source);
		}
		catch (FileNotFoundException e)
		{
			// The resolver's message names the resource and the assembly. When the assembly is there, say what it does have.
			EmbeddedResource wanted;
			try
			{
				wanted = AssetUri.GetEmbeddedResource(source);
			}
			catch (FileNotFoundException)
			{
				throw e;
			}

			throw new FileNotFoundException($"{e.Message} {EmbeddedResource.DescribeCandidates(wanted.Assembly, wanted.Name)}", e.FileName, e);
		}
	}

	private static async Task<Stream> OpenPackageFileAsync(Uri source, CancellationToken cancellationToken)
	{
		try
		{
			var file = await StorageFile.GetFileFromApplicationUriAsync(source).AsTask(cancellationToken).ConfigureAwait(false);

			// Where the package's files are not files on disk this stream need not be able to seek, and the caller copies it then.
			// (StorageFile.OpenAsync always gives one that can, but on the desktop it makes an empty file where there is none.)
			return await file.OpenStreamForReadAsync().ConfigureAwait(false);
		}
		catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
		{
			throw new FileNotFoundException($"The application package has no file [{source}]. {e.Message}", AssetUri.GetFileName(source), e);
		}
	}

	private static async Task<byte[]> ReadAsync(EmbeddedResource resource, CancellationToken cancellationToken)
	{
		using var stream = resource.Open();
		return await ReadAsync(stream, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<byte[]> ReadAsync(Stream stream, CancellationToken cancellationToken)
	{
		using var memory = await AssetStreams.CopyToMemoryAsync(stream, cancellationToken).ConfigureAwait(false);
		return memory.ToArray();
	}
}
