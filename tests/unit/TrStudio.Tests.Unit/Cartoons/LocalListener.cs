using System.Net;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>An HttpListener on 127.0.0.1 at a free port; a port taken between picking it and listening is replaced by another (F4).</summary>
internal sealed class LocalListener : IDisposable
{
    private LocalListener(HttpListener aListener, string aRoot) => (Listener, Root) = (aListener, aRoot);

    public HttpListener Listener { get; }

    /// <summary>http://127.0.0.1:port, without a closing slash.</summary>
    public string Root { get; }

    public static LocalListener Start(Func<int>? aPick = null)
    {
        for (var vTry = 0; ; vTry++)
        {
            var vRoot = $"http://127.0.0.1:{(aPick ?? FreePort)()}";
            var vListener = new HttpListener();
            vListener.Prefixes.Add(vRoot + "/");
            try
            {
                vListener.Start();
                return new LocalListener(vListener, vRoot);
            }
            catch (HttpListenerException) when (vTry < 20)
            {
                // Taken in between by another test running side by side: pick again. Closing a listener whose port is taken can throw
                // the same error again (it looks the port up to remove its prefix), so that is let go too.
                Close(vListener);
            }
        }
    }

    public static int FreePort()
    {
        var vProbe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        vProbe.Start();
        try
        {
            return ((IPEndPoint)vProbe.LocalEndpoint).Port;
        }
        finally
        {
            vProbe.Stop();
        }
    }

    public void Dispose() => Close(Listener);

    private static void Close(HttpListener aListener)
    {
        try
        {
            aListener.Close();
        }
        catch (HttpListenerException)
        {
            // Nothing is listening on that port for this test any more.
        }
    }
}
