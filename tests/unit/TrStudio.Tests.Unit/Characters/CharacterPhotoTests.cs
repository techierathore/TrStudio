using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Providers;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// 9 Dec 2026, cluster CHARS: a character made from a photo on Local (REQ-UI-183), each character's voice sample (REQ-UI-184),
/// photo-made characters kept on Local providers (REQ-NFR-029) and the talking video program setting (REQ-UI-191).
/// Nothing is sent anywhere: the catalog, the job pipeline, the storage and the Local voice are stand-ins.
/// </summary>
public class CharacterPhotoTests
{
    private const string UserId = "user-1";

    private readonly IModelCatalogService objCatalog = Substitute.For<IModelCatalogService>();
    private readonly IJobOrchestrator objOrchestrator = Substitute.For<IJobOrchestrator>();
    private readonly ICharacterService objCharacterService = Substitute.For<ICharacterService>();
    private readonly ICharacterRepository objCharacters = Substitute.For<ICharacterRepository>();
    private readonly IAssetRepository objAssets = Substitute.For<IAssetRepository>();
    private readonly IAssetStorage objStorage = Substitute.For<IAssetStorage>();

    private static RegistryModel KeepFaceModel() => new()
    {
        Id = "comfy-keep-face",
        DisplayName = "Qwen keep the face",
        Task = GenerationTaskType.ImageToImage,
        ProviderKind = ProviderKind.ComfyUi,
        IsEnabled = true,
        IsReady = true
    };

    private CharacterPhotoService CreateService(LocalVoiceClient? aVoice = null)
    {
        objStorage.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns(aCall => Task.FromResult("/store/" + aCall.Arg<string>()));
        return new CharacterPhotoService(objCatalog, objOrchestrator, objCharacterService, objCharacters, objAssets, objStorage, aVoice);
    }

    private static byte[] Wav(double aSeconds, int aRate = 8000)
    {
        var vData = new byte[(int)(aSeconds * aRate) * 2];
        var vOut = new MemoryStream();
        using (var vWriter = new BinaryWriter(vOut, Encoding.ASCII, true))
        {
            vWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
            vWriter.Write(36 + vData.Length);
            vWriter.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            vWriter.Write(16);
            vWriter.Write((short)1);
            vWriter.Write((short)1);
            vWriter.Write(aRate);
            vWriter.Write(aRate * 2);
            vWriter.Write((short)2);
            vWriter.Write((short)16);
            vWriter.Write(Encoding.ASCII.GetBytes("data"));
            vWriter.Write(vData.Length);
            vWriter.Write(vData);
        }

        return vOut.ToArray();
    }

    /// <summary>MPEG-1 layer 3 at 128 kbps and 44.1 kHz: each frame is 417 bytes and lasts 26.12 ms.</summary>
    private static byte[] Mp3(int aFrames)
    {
        var vOut = new byte[aFrames * 417];
        for (var vFrame = 0; vFrame < aFrames; vFrame++)
        {
            vOut[vFrame * 417] = 0xFF;
            vOut[vFrame * 417 + 1] = 0xFB;
            vOut[vFrame * 417 + 2] = 0x90;
        }

        return vOut;
    }

    private static CharacterResponse Created(Guid aId) => new() { CharacterId = aId, Name = "Avik", Seed = 4242, IsRealPerson = true, IsAdult = false };

    // ----- REQ-UI-184: the voice sample --------------------------------------------------------------------------------

    /// <summary>REQ-UI-184: a 6 second clip is accepted and its length is read from the file; 1 and 20 second clips are refused in plain words.</summary>
    [Fact(DisplayName = "REQ-UI-184 VoiceSampleLengthIsReadAndHeldTo2To15Seconds")]
    public void VoiceSampleLengthIsReadAndHeldTo2To15Seconds()
    {
        Assert.Equal(6.0, VoiceSampleRules.Seconds(Wav(6), ".wav")!.Value, 2);
        Assert.Null(VoiceSampleRules.Problem(6.0));
        Assert.Contains("must be 2 to 15 seconds", VoiceSampleRules.Problem(1.0));
        Assert.Contains("Cut it shorter", VoiceSampleRules.Problem(20.0));
        Assert.Contains("could not be read", VoiceSampleRules.Problem(null));
        Assert.Equal(6.0, VoiceSampleRules.Seconds(Mp3(230), ".mp3")!.Value, 1);
        Assert.Null(VoiceSampleRules.Seconds(new byte[] { 1, 2, 3 }, ".wav"));
    }

    /// <summary>REQ-UI-184: a 6 second clip picked for Avik is kept as an audio asset and on the character with its length.</summary>
    [Fact(DisplayName = "REQ-UI-184 SixSecondClipIsKeptForTheCharacter")]
    public async Task SixSecondClipIsKeptForTheCharacter()
    {
        var vId = Guid.NewGuid();
        objCharacters.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new Character { CharacterId = vId, UserId = UserId, Name = "Avik" });
        objCharacterService.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new CharacterResponse { CharacterId = vId, Name = "Avik", VoiceSampleSeconds = 6.0 });

        var vResponse = await CreateService().SaveVoiceSampleAsync(vId, "avik.wav", Wav(6), UserId);

        Assert.Equal(6.0, vResponse.VoiceSampleSeconds);
        await objAssets.Received(1).InsertAsync(Arg.Is<GeneratedAsset>(aAsset => aAsset.Kind == "audio" && aAsset.UserId == UserId && aAsset.ModelId == TrStudio.Engine.Domain.Characters.CharacterVoiceOrigin.RecordingModelId), Arg.Any<CancellationToken>());
        await objCharacters.Received(1).SetVoiceSampleAsync(vId, Arg.Is<Guid?>(aAsset => aAsset != null), 6.0, UserId, Arg.Any<CancellationToken>());
    }

    /// <summary>REQ-UI-184: a clip that is too short, too long or not a WAV or MP3 is refused and nothing is kept.</summary>
    [Fact(DisplayName = "REQ-UI-184 WrongClipIsRefusedAndNothingIsKept")]
    public async Task WrongClipIsRefusedAndNothingIsKept()
    {
        var vId = Guid.NewGuid();
        objCharacters.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new Character { CharacterId = vId, UserId = UserId, Name = "Avik" });
        var vService = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => vService.SaveVoiceSampleAsync(vId, "short.wav", Wav(1), UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => vService.SaveVoiceSampleAsync(vId, "long.wav", Wav(20), UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => vService.SaveVoiceSampleAsync(vId, "voice.ogg", Wav(6), UserId));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => vService.SaveVoiceSampleAsync(Guid.NewGuid(), "avik.wav", Wav(6), UserId));
        await objAssets.DidNotReceiveWithAnyArgs().InsertAsync(default!);
        await objCharacters.DidNotReceiveWithAnyArgs().SetVoiceSampleAsync(default, default, default, default!);
    }

    /// <summary>REQ-UI-184: "Speak with Local voice" has the Local voice speak a sample, fitted to 2 to 15 seconds, and keeps it.</summary>
    [Fact(DisplayName = "REQ-UI-184 LocalVoiceSpeaksTheSampleAndItIsKept")]
    public async Task LocalVoiceSpeaksTheSampleAndItIsKept()
    {
        var vId = Guid.NewGuid();
        objCharacters.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new Character { CharacterId = vId, UserId = UserId, Name = "Avik" });
        objCharacterService.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new CharacterResponse { CharacterId = vId, Name = "Avik" });
        var vVoice = new SpeakingVoice(Wav(0.8));

        await CreateService(vVoice).SpeakVoiceSampleAsync(vId, UserId);

        Assert.Equal("avik", vVoice.VoiceKeyUsed);
        Assert.Contains("Avik", vVoice.TextSpoken);
        // 0.8 seconds is under the 2 second floor: quiet is added at the end.
        await objCharacters.Received(1).SetVoiceSampleAsync(vId, Arg.Is<Guid?>(aAsset => aAsset != null), Arg.Is<double?>(aSeconds => aSeconds >= 2.0 && aSeconds <= 15.0), UserId, Arg.Any<CancellationToken>());
    }

    /// <summary>REQ-UI-184: with the Local voice off, the creator is told in plain words and nothing is kept.</summary>
    [Fact(DisplayName = "REQ-UI-184 LocalVoiceDownIsAPlainMessage")]
    public async Task LocalVoiceDownIsAPlainMessage()
    {
        var vId = Guid.NewGuid();
        objCharacters.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(new Character { CharacterId = vId, UserId = UserId, Name = "Avik" });

        var vNone = await Assert.ThrowsAsync<ArgumentException>(() => CreateService(null).SpeakVoiceSampleAsync(vId, UserId));
        Assert.Contains("not available", vNone.Message);
        var vDown = await Assert.ThrowsAsync<ArgumentException>(() => CreateService(new SpeakingVoice(null)).SpeakVoiceSampleAsync(vId, UserId));
        Assert.Contains("No local voice answered", vDown.Message);
        await objAssets.DidNotReceiveWithAnyArgs().InsertAsync(default!);
    }

    // ----- REQ-UI-183: make from a photo -------------------------------------------------------------------------------

    /// <summary>REQ-UI-183: the written look is filled in when none is typed, and the prompt keeps the face, skin tone, age and hair.</summary>
    [Fact(DisplayName = "REQ-UI-183 LookIsFilledInAndPromptKeepsFaceSkinAgeAndHair")]
    public void LookIsFilledInAndPromptKeepsFaceSkinAgeAndHair()
    {
        var vLook = CharacterPhotoService.DefaultLook("Avik");
        Assert.StartsWith("Avik:", vLook);
        Assert.Contains("face, skin tone, age and hair", vLook);
        var vPrompt = CharacterPhotoService.Prompt("Avik in a green kurta");
        Assert.Contains("3D cartoon", vPrompt);
        Assert.Contains("Keep this person's face, skin tone, age and hair", vPrompt);
        Assert.EndsWith("Avik in a green kurta", vPrompt);
    }

    /// <summary>REQ-UI-183: only the ComfyUI keep-the-face model counts; with none saved the creator is told what to save.</summary>
    [Fact(DisplayName = "REQ-UI-183 OnlyALocalKeepTheFaceModelIsUsed")]
    public async Task OnlyALocalKeepTheFaceModelIsUsed()
    {
        var vPaid = new RegistryModel { Id = "venice-edit", DisplayName = "Venice edit", Task = GenerationTaskType.ImageToImage, ProviderKind = ProviderKind.Venice, IsEnabled = true };
        var vOff = new RegistryModel { Id = "comfy-off", DisplayName = "Off", Task = GenerationTaskType.ImageToImage, ProviderKind = ProviderKind.ComfyUi, IsEnabled = false };
        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel> { vPaid, vOff });
        var vNone = await CreateService().ModelAsync();
        Assert.Null(vNone.Model);
        Assert.Contains("keep the face", vNone.Note);

        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel> { vPaid, vOff, KeepFaceModel() });
        var vFound = await CreateService().ModelAsync();
        Assert.Equal("comfy-keep-face", vFound.Model!.Id);
        Assert.Contains("never leaves this Mac", vFound.Note);
        Assert.Contains("$0.00", vFound.Note);
    }

    /// <summary>
    /// REQ-UI-183: Make from photo keeps the photo, makes a character marked as from a real person's photo (never an adult persona),
    /// and queues the keep-the-face job on the Local model with the photo as its reference.
    /// </summary>
    [Fact(DisplayName = "REQ-UI-183 MakeFromPhotoMarksTheCharacterAndSendsThePhotoToTheLocalModel")]
    public async Task MakeFromPhotoMarksTheCharacterAndSendsThePhotoToTheLocalModel()
    {
        var vCharacterId = Guid.NewGuid();
        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel> { KeepFaceModel() });
        objCharacterService.CreateAsync(Arg.Any<CharacterUpsertRequest>(), UserId, Arg.Any<CancellationToken>()).Returns(Created(vCharacterId));
        objCharacterService.GetAsync(vCharacterId, UserId, Arg.Any<CancellationToken>()).Returns(new CharacterResponse { CharacterId = vCharacterId, Name = "Avik", FromPhoto = true, IsRealPerson = true });
        var vJob = Guid.NewGuid();
        JobSubmitRequest? vSent = null;
        objOrchestrator.SubmitAsync(Arg.Do<JobSubmitRequest>(aRequest => vSent = aRequest), UserId, Arg.Any<CancellationToken>()).Returns(new JobSubmitResponse { JobId = vJob });

        var vStarted = await CreateService().StartAsync(new CharacterFromPhotoRequest
        {
            Name = " Avik ",
            PhotoFileName = "IMG_2782.JPG",
            PhotoBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4 })
        }, UserId);

        Assert.Equal(vJob, vStarted.JobId);
        Assert.True(vStarted.Character!.FromPhoto);
        await objCharacterService.Received(1).CreateAsync(Arg.Is<CharacterUpsertRequest>(aRequest =>
            aRequest.Name == "Avik" && aRequest.IsRealPerson && !aRequest.IsAdult && aRequest.Realism == CharacterRealism.Stylized
            && aRequest.Description!.Contains("face, skin tone, age and hair")), UserId, Arg.Any<CancellationToken>());
        await objAssets.Received(1).InsertAsync(Arg.Is<GeneratedAsset>(aAsset => aAsset.Kind == "image" && aAsset.ModelId == "character-photo"), Arg.Any<CancellationToken>());
        await objCharacters.Received(1).SetPhotoAsync(vCharacterId, Arg.Any<Guid>(), UserId, Arg.Any<CancellationToken>());
        Assert.Equal("comfy-keep-face", vSent!.ModelId);
        Assert.Equal(GenerationTaskType.ImageToImage, vSent.Task);
        using var vParams = System.Text.Json.JsonDocument.Parse(vSent.ParamsJson);
        Assert.True(Guid.TryParse(vParams.RootElement.GetProperty("referenceAssetId").GetString(), out _));
        Assert.Contains("Keep this person's face, skin tone, age and hair", vParams.RootElement.GetProperty("prompt").GetString());
    }

    /// <summary>REQ-UI-183: a look the creator typed is used as typed; no model, no name or a wrong file stops before anything is made.</summary>
    [Fact(DisplayName = "REQ-UI-183 TypedLookIsUsedAndBadInputStopsEarly")]
    public async Task TypedLookIsUsedAndBadInputStopsEarly()
    {
        var vCharacterId = Guid.NewGuid();
        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel>());
        var vService = CreateService();
        var vPhoto = Convert.ToBase64String(new byte[] { 1, 2, 3 });

        var vNoModel = await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(new CharacterFromPhotoRequest { Name = "Avik", PhotoFileName = "a.jpg", PhotoBase64 = vPhoto }, UserId));
        Assert.Contains("keep the face", vNoModel.Message);

        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel> { KeepFaceModel() });
        await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(new CharacterFromPhotoRequest { Name = " ", PhotoFileName = "a.jpg", PhotoBase64 = vPhoto }, UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(new CharacterFromPhotoRequest { Name = "Avik", PhotoFileName = "a.gif", PhotoBase64 = vPhoto }, UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(new CharacterFromPhotoRequest { Name = "Avik", PhotoFileName = "a.jpg", PhotoBase64 = "not base64!" }, UserId));
        await objCharacterService.DidNotReceiveWithAnyArgs().CreateAsync(default!, default!);

        objCharacterService.CreateAsync(Arg.Any<CharacterUpsertRequest>(), UserId, Arg.Any<CancellationToken>()).Returns(Created(vCharacterId));
        objOrchestrator.SubmitAsync(Arg.Any<JobSubmitRequest>(), UserId, Arg.Any<CancellationToken>()).Returns(new JobSubmitResponse { JobId = Guid.NewGuid() });
        await vService.StartAsync(new CharacterFromPhotoRequest { Name = "Avik", Look = "Avik in a green kurta", PhotoFileName = "a.png", PhotoBase64 = vPhoto }, UserId);
        await objCharacterService.Received(1).CreateAsync(Arg.Is<CharacterUpsertRequest>(aRequest => aRequest.Description == "Avik in a green kurta"), UserId, Arg.Any<CancellationToken>());
    }

    /// <summary>REQ-UI-183: when the job is refused, the character is not left behind with no picture.</summary>
    [Fact(DisplayName = "REQ-UI-183 RefusedJobLeavesNoCharacterBehind")]
    public async Task RefusedJobLeavesNoCharacterBehind()
    {
        var vCharacterId = Guid.NewGuid();
        objCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(new List<RegistryModel> { KeepFaceModel() });
        objCharacterService.CreateAsync(Arg.Any<CharacterUpsertRequest>(), UserId, Arg.Any<CancellationToken>()).Returns(Created(vCharacterId));
        objOrchestrator.SubmitAsync(Arg.Any<JobSubmitRequest>(), UserId, Arg.Any<CancellationToken>()).Returns<Task<JobSubmitResponse>>(_ => throw new ArgumentException("ComfyUI is off."));

        var vException = await Assert.ThrowsAsync<ArgumentException>(() => CreateService().StartAsync(new CharacterFromPhotoRequest { Name = "Avik", PhotoFileName = "a.jpg", PhotoBase64 = Convert.ToBase64String(new byte[] { 1 }) }, UserId));

        Assert.Equal("ComfyUI is off.", vException.Message);
        await objCharacters.Received(1).DeleteAsync(vCharacterId, UserId, Arg.Any<CancellationToken>());
    }

    /// <summary>REQ-UI-183 and BRD-80: a character made from a photo stays marked as a real person and never an adult persona, even when an update says otherwise.</summary>
    [Fact(DisplayName = "REQ-UI-183 PhotoCharacterStaysMarkedAsRealPersonOnUpdate")]
    public async Task PhotoCharacterStaysMarkedAsRealPersonOnUpdate()
    {
        var vId = Guid.NewGuid();
        var vStored = new Character { CharacterId = vId, UserId = UserId, Name = "Avik", PhotoAssetId = Guid.NewGuid(), IsRealPerson = true, IsAdult = false, ReferenceAssetsJson = "[]" };
        objCharacters.GetAsync(vId, UserId, Arg.Any<CancellationToken>()).Returns(vStored);
        var vService = new CharacterService(objCharacters, NullLogger<CharacterService>.Instance);

        var vResponse = await vService.UpdateAsync(vId, new CharacterUpsertRequest { Name = "Avik", Description = "new look", IsRealPerson = false, IsAdult = true }, UserId);

        Assert.True(vResponse!.IsRealPerson);
        Assert.False(vResponse.IsAdult);
        Assert.True(vResponse.FromPhoto);
        Assert.Equal(SafetyClass.RealPersonGated, vResponse.SafetyClass);
    }

    // ----- REQ-NFR-029: only Local -------------------------------------------------------------------------------------

    private PhotoCharacterGuard GuardWithAvik(out Character aAvik)
    {
        aAvik = new Character
        {
            CharacterId = Guid.NewGuid(),
            UserId = UserId,
            Name = "Avik",
            PhotoAssetId = Guid.NewGuid(),
            VoiceSampleAssetId = Guid.NewGuid(),
            ReferenceAssetsJson = $"[\"{Guid.NewGuid():D}\"]"
        };
        var vPlain = new Character { CharacterId = Guid.NewGuid(), UserId = UserId, Name = "Meera", ReferenceAssetsJson = "[]" };
        objCharacters.ListAsync(UserId, Arg.Any<CancellationToken>()).Returns(new List<Character> { aAvik, vPlain });
        return new PhotoCharacterGuard(objCharacters);
    }

    private static RegistryModel Model(ProviderKind aKind, string aName) => new() { Id = aName.ToLowerInvariant(), DisplayName = aName, ProviderKind = aKind };

    /// <summary>REQ-NFR-029: a paid model is refused for a photo-made character, by its id, its photo, its picture or its voice sample, with a plain message.</summary>
    [Fact(DisplayName = "REQ-NFR-029 PaidModelIsRefusedForAPhotoMadeCharacter")]
    public async Task PaidModelIsRefusedForAPhotoMadeCharacter()
    {
        var vGuard = GuardWithAvik(out var vAvik);
        var vVenice = Model(ProviderKind.Venice, "Venice Wan");

        foreach (var vId in new[] { vAvik.CharacterId, vAvik.PhotoAssetId!.Value, vAvik.VoiceSampleAssetId!.Value, Guid.Parse(System.Text.Json.JsonSerializer.Deserialize<List<string>>(vAvik.ReferenceAssetsJson)![0]) })
        {
            var vRefusal = await vGuard.RefusalForJobAsync(vVenice, $"{{\"prompt\":\"x\",\"referenceAssetId\":\"{vId:D}\"}}", UserId);
            Assert.NotNull(vRefusal);
            Assert.StartsWith("Avik was made from a real person's photo", vRefusal);
            Assert.Contains("Venice Wan is a paid model", vRefusal);
            Assert.Contains("nothing was sent", vRefusal);
            Assert.EndsWith("Pick a Local model instead.", vRefusal);
        }
    }

    /// <summary>REQ-NFR-029: RunPod counts as not Local and says so.</summary>
    [Fact(DisplayName = "REQ-NFR-029 RunPodCountsAsNotLocal")]
    public async Task RunPodCountsAsNotLocal()
    {
        var vGuard = GuardWithAvik(out var vAvik);

        var vRefusal = await vGuard.RefusalForJobAsync(Model(ProviderKind.RunPod, "RunPod Video"), $"{{\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}", UserId);

        Assert.Contains("RunPod is not Local", vRefusal);
        Assert.False(PhotoCharacterGuard.IsLocal(ProviderKind.RunPod));
        Assert.False(PhotoCharacterGuard.IsLocal(ProviderKind.Venice));
        Assert.False(PhotoCharacterGuard.IsLocal(ProviderKind.HeyGen));
        Assert.False(PhotoCharacterGuard.IsLocal(ProviderKind.ClosedApi));
        Assert.True(PhotoCharacterGuard.IsLocal(ProviderKind.ComfyUi));
        Assert.True(PhotoCharacterGuard.IsLocal(ProviderKind.OnnxLocal));
    }

    /// <summary>
    /// REQ-FN-171 (BRD-324): a ComfyUI job on a RunPod computer is refused for a photo-made character, by the job's server or the
    /// call's server scope, and so is one on any other computer on the internet; the same job on a ComfyUI server of the home network goes.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-171 PhotoCharacterIsNeverSentToARunPodComfyServer")]
    public async Task PhotoCharacterIsNeverSentToARunPodComfyServer()
    {
        GuardWithAvik(out var vAvik);
        var vPod = new ComfyServerContext(Guid.NewGuid(), "RunPod · card", "https://pod.example", string.Empty, string.Empty, "pw", "pod1");
        var vMac = new ComfyServerContext(Guid.NewGuid(), "Mac", "http://192.168.1.20:8188", string.Empty, string.Empty);
        var vFar = new ComfyServerContext(Guid.NewGuid(), "Somewhere", "https://comfy.example.com", string.Empty, string.Empty);
        var vServers = Substitute.For<IComfyServerResolver>();
        vServers.ResolveAsync(vPod.ServerId, Arg.Any<CancellationToken>()).Returns(vPod);
        vServers.ResolveAsync(vMac.ServerId, Arg.Any<CancellationToken>()).Returns(vMac);
        vServers.ResolveAsync(vFar.ServerId, Arg.Any<CancellationToken>()).Returns(vFar);
        var vGuard = new PhotoCharacterGuard(objCharacters, vServers);
        var vComfy = Model(ProviderKind.ComfyUi, "Local video");

        var vRefusal = await vGuard.RefusalForJobAsync(vComfy, $"{{\"comfyServerId\":\"{vPod.ServerId:D}\",\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}", UserId);
        Assert.Contains("RunPod is not Local", vRefusal);
        Assert.Null(await vGuard.RefusalForJobAsync(vComfy, $"{{\"comfyServerId\":\"{vMac.ServerId:D}\",\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}", UserId));

        Assert.NotNull(await vGuard.RefusalForJobAsync(vComfy, $"{{\"comfyServerId\":\"{vFar.ServerId:D}\",\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}", UserId));

        using (ComfyServerScope.Enter(vFar))
        {
            Assert.NotNull(await vGuard.RefusalForNamesAsync(vComfy, new[] { "Avik" }, "The Tea Stall", UserId));
        }

        using (ComfyServerScope.Enter(vPod))
        {
            Assert.NotNull(await vGuard.RefusalForNamesAsync(vComfy, new[] { "Avik" }, "The Tea Stall", UserId));
        }

        using (ComfyServerScope.Enter(vMac))
        {
            Assert.Null(await vGuard.RefusalForNamesAsync(vComfy, new[] { "Avik" }, "The Tea Stall", UserId));
        }
    }

    /// <summary>REQ-NFR-029: a Local model takes the photo-made character, and a paid model is fine for a job that has nothing of theirs.</summary>
    [Fact(DisplayName = "REQ-NFR-029 LocalModelTakesThePhotoCharacterAndUnrelatedJobsAreNotTouched")]
    public async Task LocalModelTakesThePhotoCharacterAndUnrelatedJobsAreNotTouched()
    {
        var vGuard = GuardWithAvik(out var vAvik);
        var vParams = $"{{\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}";

        Assert.Null(await vGuard.RefusalForJobAsync(Model(ProviderKind.ComfyUi, "Local video"), vParams, UserId));
        Assert.Null(await vGuard.RefusalForJobAsync(Model(ProviderKind.Venice, "Venice Wan"), $"{{\"referenceAssetId\":\"{Guid.NewGuid():D}\"}}", UserId));
        Assert.Null(await vGuard.RefusalForJobAsync(Model(ProviderKind.Venice, "Venice Wan"), null, UserId));
        Assert.Null(await vGuard.RefusalForJobAsync(Model(ProviderKind.Venice, "Venice Wan"), "{}", UserId));
    }

    /// <summary>REQ-NFR-029: an episode on a paid video model is refused when the script names a photo-made character, by name or as "Name (Title)".</summary>
    [Fact(DisplayName = "REQ-NFR-029 EpisodeOnAPaidModelIsRefusedForAPhotoMadeCharacter")]
    public async Task EpisodeOnAPaidModelIsRefusedForAPhotoMadeCharacter()
    {
        var vGuard = GuardWithAvik(out _);
        var vVenice = Model(ProviderKind.Venice, "Venice Wan");

        Assert.Contains("Avik was made from a real person's photo", await vGuard.RefusalForNamesAsync(vVenice, new[] { "Meera", "avik" }, "The Tea Stall", UserId));
        Assert.Null(await vGuard.RefusalForNamesAsync(vVenice, new[] { "Meera", "Papa" }, "The Tea Stall", UserId));
        Assert.Null(await vGuard.RefusalForNamesAsync(Model(ProviderKind.ComfyUi, "Local"), new[] { "Avik" }, "The Tea Stall", UserId));

        objCharacters.ListAsync(UserId, Arg.Any<CancellationToken>()).Returns(new List<Character> { new() { CharacterId = Guid.NewGuid(), UserId = UserId, Name = "Avik (The Tea Stall)", PhotoAssetId = Guid.NewGuid(), ReferenceAssetsJson = "[]" } });
        Assert.NotNull(await new PhotoCharacterGuard(objCharacters).RefusalForNamesAsync(vVenice, new[] { "Avik" }, "The Tea Stall", UserId));
        Assert.Null(await new PhotoCharacterGuard(objCharacters).RefusalForNamesAsync(vVenice, new[] { "Avik" }, "Another Story", UserId));
    }

    /// <summary>
    /// REQ-NFR-029: the job pipeline itself refuses a paid model for a photo-made character before anything is queued, the safety
    /// check, the price or the provider are touched, and the message is the plain one.
    /// </summary>
    [Fact(DisplayName = "REQ-NFR-029 JobPipelineRefusesAPaidModelBeforeAnythingIsSent")]
    public async Task JobPipelineRefusesAPaidModelBeforeAnythingIsSent()
    {
        var vGuard = GuardWithAvik(out var vAvik);
        var vVenice = new RegistryModel
        {
            Id = "venice-wan",
            DisplayName = "Venice Wan",
            Task = GenerationTaskType.ImageToVideo,
            ProviderKind = ProviderKind.Venice,
            IsEnabled = true,
            IsReady = true
        };
        var vJobs = Substitute.For<IJobRepository>();
        var vResolver = Substitute.For<IProviderResolver>();
        var vQueue = Substitute.For<IJobQueue>();
        var vSafety = Substitute.For<TrStudio.Models.Services.ISafetyPipeline>();
        var vCatalog = Substitute.For<IModelCatalogService>();
        vCatalog.GetVisibleAsync("venice-wan", Arg.Any<CancellationToken>()).Returns(vVenice);
        var vOrchestrator = new JobOrchestrator(
            vJobs, Substitute.For<IAssetRepository>(), Substitute.For<IGenerationLogRepository>(), vCatalog, vResolver, vQueue,
            Substitute.For<TrStudio.Engine.Domain.Progress.IProgressNotifier>(), Substitute.For<ICostEstimator>(),
            Substitute.For<ISpendLedger>(), vSafety, new CostOptions(),
            NullLogger<JobOrchestrator>.Instance, null, vGuard);

        var vRefusal = await Assert.ThrowsAsync<ArgumentException>(() => vOrchestrator.SubmitAsync(new JobSubmitRequest
        {
            ModelId = "venice-wan",
            Task = GenerationTaskType.ImageToVideo,
            ParamsJson = $"{{\"prompt\":\"Avik waves\",\"referenceAssetId\":\"{vAvik.PhotoAssetId:D}\"}}"
        }, UserId));

        Assert.Contains("Avik was made from a real person's photo", vRefusal.Message);
        Assert.Contains("nothing was sent", vRefusal.Message);
        vResolver.DidNotReceiveWithAnyArgs().Resolve(default!);
        await vSafety.DidNotReceiveWithAnyArgs().PreCheckAsync(default!);
        await vJobs.DidNotReceiveWithAnyArgs().InsertAsync(default!);
    }

    // ----- REQ-UI-191: the talking video program -----------------------------------------------------------------------

    /// <summary>REQ-UI-191: the limits talking shots are planned with, made from the numbers Episodes plans with.</summary>
    [Fact(DisplayName = "REQ-UI-191 FilmShotsInComfyUiCarryTheirLimits")]
    public void FilmShotsInComfyUiCarryTheirLimits()
    {
        var vShots = TalkingPrograms.FilmShots;

        Assert.Equal("Film shots in ComfyUI", vShots.Name);
        Assert.Equal("4 to 15 seconds a clip · frames 5 + 17n at 24 a second · sizes in steps of 32 up to 768 × 1344 · up to 4 pictures and 4 voices.", vShots.Text);
        Assert.Equal(ClipPlan.MinFrames, vShots.MinFrames);
        Assert.Equal(ClipPlan.MaxFrames, vShots.MaxFrames);
        Assert.Equal(ClipPlan.MaxShotSeconds, vShots.MaxShotSeconds);
        Assert.Same(ClipPlan.Sizes, vShots.Sizes);
        Assert.Equal(ClipPlan.MinVoiceSeconds, vShots.MinVoiceSeconds);
        Assert.Equal(ClipPlan.MaxVoiceSeconds, vShots.MaxVoiceSeconds);
    }

    private sealed class SpeakingVoice : LocalVoiceClient
    {
        private readonly byte[]? objWav;

        public SpeakingVoice(byte[]? aWav) : base(Substitute.For<IHttpClientFactory>(), new LocalVoiceOptions())
        {
            objWav = aWav;
        }

        public string? VoiceKeyUsed { get; private set; }

        public string? TextSpoken { get; private set; }

        public override Task<LocalVoiceSpeech> SpeakAsync(string aText, string aLanguage, string aVoiceKey, long? aSeed = null, CancellationToken aCancellationToken = default)
        {
            VoiceKeyUsed = aVoiceKey;
            TextSpoken = aText;
            return objWav is null
                ? throw new LocalVoiceException("No local voice answered.")
                : Task.FromResult(new LocalVoiceSpeech { Wav = objWav, AudioSeconds = 0.8 });
        }
    }
}
