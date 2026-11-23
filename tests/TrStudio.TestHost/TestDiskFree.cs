using TrStudio.Models.Entities;
using TrStudio.Models.Services;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY (owner run of 22 Nov 2026, REQ-UI-126): the free disk space Hardware &amp; Setup is told, so a check
/// can show the low-disk warning without filling a disk. Null reports the real free space. Set through
/// <c>POST /test/disk-free?gb=N</c> (no gb clears it). Never in the shipped app.
/// </summary>
public sealed class TestDiskFree
{
    /// <summary>The free space to report, in GB; null for the real one.</summary>
    public double? Gb { get; set; }
}

/// <summary>TEST ONLY: the real detector, with the free disk space replaced while <see cref="TestDiskFree"/> holds one.</summary>
public sealed class TestDiskFreeDetector : ICapabilityDetector
{
    private readonly ICapabilityDetector objInner;
    private readonly TestDiskFree objDisk;

    /// <summary>Creates the stand-in.</summary>
    /// <param name="aInner">The real detector.</param>
    /// <param name="aDisk">The free space to report.</param>
    public TestDiskFreeDetector(ICapabilityDetector aInner, TestDiskFree aDisk)
    {
        objInner = aInner;
        objDisk = aDisk;
    }

    /// <inheritdoc />
    public async Task<HostCapabilityReport> DetectAsync(CancellationToken aCancellationToken = default)
    {
        var vReport = await objInner.DetectAsync(aCancellationToken).ConfigureAwait(false);
        if (objDisk.Gb is { } vGb)
        {
            // A copy: the real detector keeps its report in a cache, which must keep the real figure.
            vReport = System.Text.Json.JsonSerializer.Deserialize<HostCapabilityReport>(System.Text.Json.JsonSerializer.Serialize(vReport))!;
            vReport.FreeDiskGb = vGb;
        }

        return vReport;
    }
}
