#nullable enable

using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// A web server on this machine for one test. Its address says what it answers: <c>/404/page</c> and <c>/404/picture</c>
/// give the status 404 with a page or with the document of the test as the body (any status goes there),
/// <c>/redirect/200/picture</c> sends the client on to the rest of the path, and <c>/no-http</c> is no HTTP at all.
/// </summary>
/// <remarks>
/// The add-in suites that need one carry a copy, because they do not reference this project:
/// src/AddIns/Platform.UI.CommandBar.Tests/LoopbackWebServer.cs and
/// src/UIReqs/Platform.UI.AddIn.Svg/Support/LoopbackWebServer.cs.
/// </remarks>
internal sealed class LoopbackWebServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly byte[] _document;
	private readonly Task _mayAnswer;
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Starts the server.</summary>
	/// <param name="document">The body of an answer whose path ends in <c>/picture</c>.</param>
	/// <param name="mayAnswer">No request is answered before this has completed; null answers at once.</param>
	internal LoopbackWebServer(byte[] document, Task? mayAnswer = null)
	{
		_document = document;
		_mayAnswer = mayAnswer ?? Task.CompletedTask;
		_listener.Start();
		_ = ServeAsync();
	}

	/// <summary>Completes when the first request has arrived.</summary>
	internal Task Asked => _asked.Task;

	/// <summary>The address that gets an answer.</summary>
	/// <param name="answer">The answer, for example <c>404/page</c>.</param>
	/// <returns>An http URI.</returns>
	internal Uri UriOf(string answer) => new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{answer}");

	/// <inheritdoc />
	public void Dispose()
	{
		_stop.Cancel();
		_listener.Dispose();
	}

	private async Task ServeAsync()
	{
		try
		{
			while (true)
			{
				using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
				await using var stream = client.GetStream();
				var request = new byte[4096];
				var length = await stream.ReadAsync(request, _stop.Token);
				_asked.TrySetResult();
				await _mayAnswer.WaitAsync(_stop.Token);
				//"GET /404/page HTTP/1.1"
				var path = Encoding.ASCII.GetString(request, 0, length).Split(' ', 3)[1].TrimStart('/');
				await stream.WriteAsync(AnswerTo(path), _stop.Token);
			}
		}
		catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException or IOException)
		{
			//The test is over.
		}
	}

	private byte[] AnswerTo(string path)
	{
		if (path == "no-http")
		{
			return Encoding.ASCII.GetBytes("This is not HTTP.\r\n\r\n");
		}

		if (path.StartsWith("redirect/", StringComparison.Ordinal))
		{
			return Encoding.ASCII.GetBytes($"HTTP/1.1 302 Status\r\nLocation: {UriOf(path["redirect/".Length..])}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
		}

		var body = path.EndsWith("/picture", StringComparison.Ordinal) ? _document : Encoding.ASCII.GetBytes("This is not a picture.");
		var head = $"HTTP/1.1 {path.Split('/')[0]} Status\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
		return [.. Encoding.ASCII.GetBytes(head), .. body];
	}
}
