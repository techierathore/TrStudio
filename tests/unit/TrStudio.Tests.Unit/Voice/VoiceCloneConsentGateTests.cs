using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// Unit tests for <see cref="VoiceCloneService"/> (FN-032 / SAFE-03): a real-person clone is BLOCKED
/// until granted consent evidence exists, a real-person clone with consent proceeds to registration,
/// and a fully-synthetic clone proceeds ungated.
/// </summary>
public sealed class VoiceCloneConsentGateTests : IDisposable
{
    private static readonly byte[] Sound = [1, 2, 3];
    private static readonly string Recording = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Sound));
    private readonly string objFolder = Path.Combine(TestTemp.Root, "trstudio-clone-gate", Guid.NewGuid().ToString("N"));
    private readonly IAssetStorage objStorage = Substitute.For<IAssetStorage>();
    private readonly IVoiceConsentService objConsentService = Substitute.For<IVoiceConsentService>();
    private readonly IVoiceCloneRepository objRepository = Substitute.For<IVoiceCloneRepository>();

    private VoiceCloneService CreateService()
        => new(objConsentService, objRepository, objStorage, NullLogger<VoiceCloneService>.Instance);

    /// <summary>Keeps the disposable recording in a disposable folder.</summary>
    public VoiceCloneConsentGateTests()
    {
        objStorage.RootPath.Returns(objFolder);
        new VoiceSampleStore(objStorage).KeepAsync(Sound, "user-1").GetAwaiter().GetResult();
    }

    /// <summary>Removes it.</summary>
    public void Dispose() => Directory.Delete(objFolder, recursive: true);

    /// <summary>A real-person clone with no recorded consent is blocked and never registered.</summary>
    [Fact]
    public async Task RealPersonWithoutConsentIsBlocked()
    {
        objConsentService.CloneRefusalAsync(Arg.Any<VoiceCloneRequest>(), "user-1", Arg.Any<CancellationToken>()).Returns("no consent in force");

        var vResult = await CreateService().RequestCloneAsync(
            new VoiceCloneRequest { VoiceName = "Jai clone", IsRealPerson = true, NotACharacter = true, RecordingHash = Recording, SampleReference = VoiceSampleStore.Mark + Recording }, "user-1");

        Assert.True(vResult.Blocked);
        Assert.False(vResult.ConsentVerified);
        Assert.Equal("BlockedNoConsent", vResult.Status);
        Assert.Null(vResult.CloneId);
        await objRepository.DidNotReceive().InsertAsync(Arg.Any<VoiceClone>(), Arg.Any<CancellationToken>());
    }

    /// <summary>A real-person clone the consent service refuses for want of a person and a recording is blocked and never registered.</summary>
    [Fact]
    public async Task RealPersonWithoutSubjectReferenceIsBlocked()
    {
        objConsentService.CloneRefusalAsync(Arg.Any<VoiceCloneRequest>(), "user-1", Arg.Any<CancellationToken>()).Returns("Choose whose voice this recording is.");
        var vResult = await CreateService().RequestCloneAsync(
            new VoiceCloneRequest { VoiceName = "No subject", IsRealPerson = true, SubjectReference = null }, "user-1");

        Assert.True(vResult.Blocked);
        Assert.Equal("BlockedNoConsent", vResult.Status);
        await objRepository.DidNotReceive().InsertAsync(Arg.Any<VoiceClone>(), Arg.Any<CancellationToken>());
    }

    /// <summary>A real-person clone with granted consent is registered.</summary>
    [Fact]
    public async Task RealPersonWithConsentIsRegistered()
    {
        objConsentService.CloneRefusalAsync(Arg.Any<VoiceCloneRequest>(), "user-1", Arg.Any<CancellationToken>()).Returns((string?)null);

        var vResult = await CreateService().RequestCloneAsync(
            new VoiceCloneRequest { VoiceName = "Jai clone", IsRealPerson = true, NotACharacter = true, RecordingHash = Recording, SampleReference = VoiceSampleStore.Mark + Recording }, "user-1");

        Assert.False(vResult.Blocked);
        Assert.True(vResult.ConsentVerified);
        Assert.NotNull(vResult.CloneId);
        await objRepository.Received(1).InsertAsync(
            Arg.Is<VoiceClone>(aClone => aClone.IsRealPerson && aClone.SubjectReference == "someone#sound:" + Recording),
            Arg.Any<CancellationToken>());
    }

    /// <summary>A synthetic clone proceeds without any consent check.</summary>
    [Fact]
    public async Task SyntheticCloneProceedsUngated()
    {
        var vResult = await CreateService().RequestCloneAsync(
            new VoiceCloneRequest { VoiceName = "Made-up voice", IsRealPerson = false }, "user-1");

        Assert.False(vResult.Blocked);
        Assert.True(vResult.IsSynthetic);
        Assert.NotNull(vResult.CloneId);
        await objConsentService.DidNotReceive().CloneRefusalAsync(Arg.Any<VoiceCloneRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await objRepository.Received(1).InsertAsync(Arg.Any<VoiceClone>(), Arg.Any<CancellationToken>());
    }
}
