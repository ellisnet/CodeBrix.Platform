using System;
using System.Collections.Concurrent;
using System.Threading;
using CodeBrix.Platform.UI.TestHeads;

namespace CodeBrix.Platform.UI.VideoPlayer.Tests;

/// <summary>
/// Gets a real graphics device on a machine with no display, so that the graphics render path is tested rather than
/// merely compiled.
/// </summary>
/// <remarks>
/// <para>
/// It is a <see cref="TestGraphiteHead" />: the platform's software WebGPU adapter with a Graphite context and one
/// recorder on it, exactly as a head has them.
/// </para>
/// <para>
/// A recorder belongs to ONE thread, and a test runner does not promise which thread a test runs on, so every piece of
/// work is marshalled onto this class's own thread through <see cref="Run" />.
/// </para>
/// <para>
/// When no such device can be had, <see cref="IsAvailable"/> is false and the tests that need one skip themselves rather
/// than fail. What could not be arranged is said out loud in <see cref="UnavailableReason" />.
/// </para>
/// </remarks>
internal static class HeadlessGraphicsContext
{
    private static readonly BlockingCollection<Action> Work = new BlockingCollection<Action>();
    private static readonly object Gate = new object();

    private static bool started;
    private static TestGraphiteHead? graphics;
    private static string? unavailableReason;

    /// <summary>True when a graphics device could be created on this machine.</summary>
    internal static bool IsAvailable
    {
        get
        {
            Start();
            return graphics != null;
        }
    }

    /// <summary>Why no graphics device could be created, or null when one could.</summary>
    internal static string? UnavailableReason
    {
        get
        {
            Start();
            return unavailableReason;
        }
    }

    /// <summary>Runs a piece of work on the thread that owns the graphics device.</summary>
    /// <param name="action">What to do with it.</param>
    /// <exception cref="InvalidOperationException">There is no graphics device on this machine.</exception>
    internal static void Run(Action<TestGraphiteHead> action)
    {
        Start();

        if (graphics == null)
        {
            throw new InvalidOperationException(
                "There is no headless graphics device on this machine: " + unavailableReason);
        }

        Post(() => action(graphics));
    }

    /// <summary>
    /// Runs a piece of work on a graphics CARD, for the one kind of claim the software adapter cannot stand in for: how a
    /// real device's texture filter rounds.
    /// </summary>
    /// <param name="action">What to do with it.</param>
    /// <returns>Null when it ran, or why this machine has no graphics card to run it on.</returns>
    internal static string? RunOnHardware(Action<TestGraphiteHead> action)
    {
        Start();
        string? missing = null;
        Post(() =>
        {
            using TestGraphiteHead? card = TestGraphiteHead.TryCreate(out missing, hardware: true);
            if (card != null) action(card);
        });

        return missing;
    }

    private static void Post(Action action)
    {
        using ManualResetEventSlim finished = new ManualResetEventSlim(false);
        Exception? failure = null;

        Work.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            finally
            {
                finished.Set();
            }
        });

        finished.Wait();
        if (failure != null) throw new GraphicsWorkFailedException(failure);
    }

    private static void Start()
    {
        lock (Gate)
        {
            if (started) return;
            started = true;

            Thread thread = new Thread(Pump)
            {
                IsBackground = true,
                Name = "headless-graphics",
            };

            thread.Start();

            using ManualResetEventSlim ready = new ManualResetEventSlim(false);
            Work.Add(() =>
            {
                try
                {
                    graphics = TestGraphiteHead.TryCreate(out unavailableReason);
                }
                catch (Exception exception)
                {
                    unavailableReason = exception.GetType().Name + ": " + exception.Message;
                }
                finally
                {
                    ready.Set();
                }
            });

            ready.Wait();
        }
    }

    private static void Pump()
    {
        foreach (Action action in Work.GetConsumingEnumerable()) action();
    }
}

/// <summary>Carries a failure that happened on the graphics thread back to the test that caused it.</summary>
public sealed class GraphicsWorkFailedException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="inner">What actually went wrong, on the graphics thread.</param>
    public GraphicsWorkFailedException(Exception inner)
        : base("Work on the headless graphics thread failed: " + inner.Message, inner)
    {
    }
}
