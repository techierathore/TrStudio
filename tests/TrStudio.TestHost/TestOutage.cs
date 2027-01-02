namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY: which engine route the screens cannot reach right now. Set through
/// <c>POST /test/outage?path=…</c>; an empty path clears it. Lets a headless check see what a screen
/// does when a service it calls is down, without stopping the engine.
/// </summary>
public sealed class TestOutage
{
    private volatile string? objPath;

    public string? Path
    {
        get => objPath;
        set => objPath = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Only calls of this kind, such as PUT; null for all.</summary>
    public string? Method { get; set; }

    /// <summary>How long such a call waits before it fails.</summary>
    public TimeSpan Wait { get; set; }

    /// <summary>Whether such a call goes on after the wait, as on a slow line, and does not fail.</summary>
    public bool Passes { get; set; }
}

/// <summary>TEST ONLY: fails every call to the route <see cref="TestOutage"/> names, as an unreachable service does.</summary>
public sealed class TestOutageHandler : DelegatingHandler
{
    private readonly TestOutage objOutage;

    public TestOutageHandler(TestOutage aOutage) => objOutage = aOutage;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
    {
        var vPath = objOutage.Path;
        if (vPath is not null && aRequest.RequestUri is not null
            && (objOutage.Method is not { } vMethod || aRequest.Method.Method == vMethod)
            && aRequest.RequestUri.AbsolutePath.StartsWith(vPath, StringComparison.OrdinalIgnoreCase))
        {
            await Task.Delay(objOutage.Wait, aCancellationToken);
            if (objOutage.Passes)
            {
                return await base.SendAsync(aRequest, aCancellationToken);
            }

            throw new HttpRequestException("The service could not be reached (test outage).");
        }

        return await base.SendAsync(aRequest, aCancellationToken);
    }
}
