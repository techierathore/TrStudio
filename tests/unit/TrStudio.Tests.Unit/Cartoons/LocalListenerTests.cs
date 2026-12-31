using System.Net;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// REQ-FN-183's tests failed once when the suite ran side by side (Codex check of 30 Dec 2026, F4): each picked a free port, let it go and
/// then listened on it, and another test could take it in between. LocalListener tries again on a new port.
/// </summary>
public sealed class LocalListenerTests
{
    [Fact(DisplayName = "REQ-FN-183 a test's local listener starts on another port when the one picked was taken in between")]
    public void StartsOnAnotherPortWhenTaken()
    {
        using var vTaken = LocalListener.Start();
        var vTakenPort = new Uri(vTaken.Root).Port;
        var vPicks = new Queue<int>([vTakenPort]);

        using var vMine = LocalListener.Start(() => vPicks.Count > 0 ? vPicks.Dequeue() : LocalListener.FreePort());

        Assert.NotEqual(vTakenPort, new Uri(vMine.Root).Port);
        Assert.True(vMine.Listener.IsListening);
    }
}
