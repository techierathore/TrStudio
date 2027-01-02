using System.Text.Json;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// A character made from a real person's photo, on Local (REQ-UI-183, BRD-301), and each character's voice sample (REQ-UI-184, BRD-302).
/// The photo goes to the ComfyUI workflow saved with the purpose "keep the face" (BRD-278), which makes a 3D cartoon picture that keeps
/// the person's face, skin tone, age and hair. The character is marked as made from a real person's photo, so adult mode never offers it.
/// Nothing here calls a paid model: the photo, the picture and the voice sample stay on Local providers (REQ-NFR-029).
/// </summary>
public sealed class CharacterPhotoService
{
    /// <summary>The most a photo or a voice clip may weigh.</summary>
    public const long MaxUploadBytes = 30L * 1024 * 1024;

    /// <summary>The photo's size when the picture is made: portrait.</summary>
    public const int PictureWidth = 768;

    /// <summary>The photo's size when the picture is made: portrait.</summary>
    public const int PictureHeight = 1024;

    /// <summary>Said when no keep-the-face model is saved.</summary>
    public const string NoModelMessage = "No keep-the-face model is saved for Local. Open ComfyUI models and save a workflow with the purpose \"keep the face\".";

    private static readonly string[] cPhotoExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

    private readonly IModelCatalogService objCatalog;
    private readonly IJobOrchestrator objOrchestrator;
    private readonly ICharacterService objCharacterService;
    private readonly ICharacterRepository objCharacters;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly LocalVoiceClient? objVoice;
    private readonly CharacterLikenessService? objLikeness;

    /// <summary>Initialises the service.</summary>
    /// <param name="aCatalog">The models a creator can pick.</param>
    /// <param name="aOrchestrator">The job pipeline.</param>
    /// <param name="aCharacterService">Makes the character row.</param>
    /// <param name="aCharacters">Characters (owner-scoped).</param>
    /// <param name="aAssets">Assets (owner-scoped).</param>
    /// <param name="aStorage">Where the files are kept on this Mac.</param>
    /// <param name="aVoice">The Local voice (null: it is not in this build).</param>
    /// <param name="aLikeness">Records that an adult agreed to the use of their photo; without it only the cartoon look is made.</param>
    public CharacterPhotoService(
        IModelCatalogService aCatalog,
        IJobOrchestrator aOrchestrator,
        ICharacterService aCharacterService,
        ICharacterRepository aCharacters,
        IAssetRepository aAssets,
        IAssetStorage aStorage,
        LocalVoiceClient? aVoice = null,
        CharacterLikenessService? aLikeness = null)
    {
        objLikeness = aLikeness;
        objCatalog = aCatalog;
        objOrchestrator = aOrchestrator;
        objCharacterService = aCharacterService;
        objCharacters = aCharacters;
        objAssets = aAssets;
        objStorage = aStorage;
        objVoice = aVoice;
    }

    /// <summary>The written look filled in for a photo-made character; the creator can change it (BRD-292).</summary>
    /// <param name="aName">The character's name.</param>
    /// <returns>The look.</returns>
    public static string DefaultLook(string aName)
        => $"{aName.Trim()}: a 3D cartoon of the person in the photo, with the same face, skin tone, age and hair. Clothes: as in the photo. Change this line to describe the clothes and the look you want.";

    /// <summary>The prompt sent with the photo: the 3D cartoon style, what must be kept, and the written look.</summary>
    /// <param name="aLook">The character's written look.</param>
    /// <returns>The prompt.</returns>
    public static string Prompt(string aLook)
        => "Make a 3D cartoon character, soft Pixar-style shading, a friendly head-and-shoulders portrait facing the camera, plain light background. "
           + "Keep this person's face, skin tone, age and hair exactly as in the photo: the same face shape, eyes, nose and mouth, the same hair colour and length, "
           + "and the same skin colour (do not make the skin lighter or darker), and the same age. " + aLook.Trim();

    /// <summary>The Local keep-the-face model and what to say about it, before anything is made.</summary>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The model (null when none is saved) and a plain sentence.</returns>
    public async Task<(RegistryModel? Model, string Note)> ModelAsync(CancellationToken aCancellationToken = default)
    {
        var vModel = (await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false))
            .Where(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi && aModel.Task == GenerationTaskType.ImageToImage)
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        return vModel is null
            ? (null, NoModelMessage)
            : (vModel, $"The picture is made on this Mac in ComfyUI with {vModel.DisplayName}. Price: $0.00. The photo never leaves this Mac.");
    }

    /// <summary>Keeps the photo, makes the character, and queues the keep-the-face picture job.</summary>
    /// <param name="aRequest">The name, optional look and the photo.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The character and the job to follow.</returns>
    /// <exception cref="ArgumentException">The name, the photo or the model is missing or wrong; the message is plain words.</exception>
    public async Task<CharacterFromPhotoStarted> StartAsync(CharacterFromPhotoRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Name))
        {
            throw new ArgumentException("Type a name for the character first.");
        }

        var vExtension = Path.GetExtension(aRequest.PhotoFileName ?? string.Empty).ToLowerInvariant();
        if (!cPhotoExtensions.Contains(vExtension))
        {
            throw new ArgumentException("The photo must be a PNG, JPG or WEBP picture.");
        }

        byte[] vBytes;
        try
        {
            vBytes = Convert.FromBase64String(aRequest.PhotoBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw new ArgumentException("The photo could not be read. Pick it again.");
        }

        if (vBytes.Length == 0 || vBytes.Length > MaxUploadBytes)
        {
            throw new ArgumentException("The photo is empty or too big (30 MB at most).");
        }

        if (aRequest.Realism == CharacterRealism.Photoreal)
        {
            // BRD-379: the realistic look keeps the photo itself as the picture; a film makes its sheets from it. No picture model is asked.
            var vKept = await AddAsIsAsync(new CharacterAsIsRequest
            {
                Name = aRequest.Name, Look = string.IsNullOrWhiteSpace(aRequest.Look) ? "as in the photo" : aRequest.Look, Picture = vBytes, Realism = CharacterRealism.Photoreal,
                IsRealPersonPhoto = true, Adult = aRequest.Adult, Agreed = aRequest.Agreed,
            }, aUserId, aCancellationToken).ConfigureAwait(false);
            return new CharacterFromPhotoStarted { CharacterId = vKept.CharacterId, JobId = null, Character = vKept };
        }

        var (vModel, _) = await ModelAsync(aCancellationToken).ConfigureAwait(false);
        if (vModel is null)
        {
            throw new ArgumentException(NoModelMessage);
        }

        var vName = aRequest.Name.Trim();
        var vLook = string.IsNullOrWhiteSpace(aRequest.Look) ? DefaultLook(vName) : aRequest.Look.Trim();
        var vPhotoId = await KeepAsync(aUserId, "image", CharacterLikenessRule.PhotoModelId, $"photo{vExtension}", vBytes, aCancellationToken).ConfigureAwait(false);

        var vCharacter = await objCharacterService.CreateAsync(new CharacterUpsertRequest
        {
            Name = vName,
            Description = vLook,
            Realism = CharacterRealism.Stylized,
            Seed = aRequest.Seed,
            IsRealPerson = true,
            // A real person's photo: never offered in adult mode (BRD-80), so it is not marked as an adult persona either.
            IsAdult = false
        }, aUserId, aCancellationToken).ConfigureAwait(false);
        await objCharacters.SetPhotoAsync(vCharacter.CharacterId, vPhotoId, aUserId, aCancellationToken).ConfigureAwait(false);

        JobSubmitResponse vSubmitted;
        try
        {
            vSubmitted = await objOrchestrator.SubmitAsync(new JobSubmitRequest
            {
                ModelId = vModel.Id,
                Task = GenerationTaskType.ImageToImage,
                Tier = vModel.Tier,
                ParamsJson = JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["prompt"] = Prompt(vLook),
                    [ComfyPurpose.ReferencePictureKey] = vPhotoId,
                    ["width"] = PictureWidth,
                    ["height"] = PictureHeight,
                    ["seed"] = vCharacter.Seed
                }),
                Seed = vCharacter.Seed
            }, aUserId, aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            // Nothing was made: do not leave a character with no picture behind.
            await objCharacters.DeleteAsync(vCharacter.CharacterId, aUserId, CancellationToken.None).ConfigureAwait(false);
            throw new ArgumentException(vException.Message);
        }

        var vFresh = await objCharacterService.GetAsync(vCharacter.CharacterId, aUserId, aCancellationToken).ConfigureAwait(false) ?? vCharacter;
        return new CharacterFromPhotoStarted { CharacterId = vCharacter.CharacterId, JobId = vSubmitted.JobId, Character = vFresh };
    }

    /// <summary>
    /// Checks a finished picture, its name, its look and its voice clip before anything is kept (BRD-337).
    /// </summary>
    /// <param name="aRequest">What was given.</param>
    /// <returns>The picture's file ending, read from its content.</returns>
    /// <exception cref="ArgumentException">Something is missing or wrong; the message is plain words.</exception>
    public static string CheckAsIs(CharacterAsIsRequest aRequest)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Name))
        {
            throw new ArgumentException("Type a name for the character first.");
        }

        if (string.IsNullOrWhiteSpace(aRequest.Look))
        {
            throw new ArgumentException("Write the look first: clothes, hair and age.");
        }

        if (aRequest.Picture is not { Length: > 0 } || aRequest.Picture.Length > MaxUploadBytes)
        {
            throw new ArgumentException("The picture is empty or too big (30 MB at most).");
        }

        if (aRequest is { IsRealPersonPhoto: true, Realism: CharacterRealism.Photoreal } and not { Adult: true, Agreed: true })
        {
            throw new ArgumentException(CharacterLikenessService.BothNeeded);
        }

        var vEnding = PictureEnding(aRequest.Picture) ?? throw new ArgumentException("The picture must be a PNG, JPG or WEBP picture.");
        if (aRequest.Voice is { } vVoice)
        {
            CheckVoice(aRequest.VoiceFileName, vVoice);
        }

        return vEnding;
    }

    /// <summary>
    /// Adds a character with a finished picture as it is (BRD-337): the file is kept byte for byte, no picture model is asked and nothing
    /// is priced. Such a character is never marked adult, because nobody said its age; one ticked as a real person's photo is marked like
    /// one made from a photo (BRD-301), so the same rules hold for it.
    /// </summary>
    /// <param name="aRequest">The name, the look, the picture and, when given, the voice clip.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The character as saved.</returns>
    /// <exception cref="CharacterExistsException">A character of that name is there already; nothing was changed.</exception>
    /// <exception cref="ArgumentException">Something is missing or wrong; nothing was kept.</exception>
    public async Task<CharacterResponse> AddAsIsAsync(CharacterAsIsRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vEnding = CheckAsIs(aRequest);
        var vRealistic = aRequest is { IsRealPersonPhoto: true, Realism: CharacterRealism.Photoreal };
        if (vRealistic && objLikeness is null)
        {
            throw new ArgumentException("The person's agreement cannot be kept in this build, so only the cartoon look can be used.");
        }

        var vName = aRequest.Name.Trim();
        if ((await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Any(aCharacter => string.Equals(aCharacter.Name.Trim(), vName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new CharacterExistsException(vName);
        }

        var vPictureId = await KeepAsync(aUserId, "image", aRequest.IsRealPersonPhoto ? CharacterLikenessRule.PhotoModelId : CharacterLikenessRule.PictureModelId, $"picture{vEnding}", aRequest.Picture, aCancellationToken).ConfigureAwait(false);
        var vCharacter = await objCharacterService.CreateAsync(new CharacterUpsertRequest
        {
            Name = vName,
            Description = aRequest.Look.Trim(),
            Realism = vRealistic ? CharacterRealism.Stylized : aRequest.Realism,
            ReferenceAssets = new List<string> { vPictureId.ToString("D") },
            IsRealPerson = aRequest.IsRealPersonPhoto,
            IsAdult = false
        }, aUserId, aCancellationToken).ConfigureAwait(false);
        try
        {
            if (aRequest.IsRealPersonPhoto)
            {
                await objCharacters.SetPhotoAsync(vCharacter.CharacterId, vPictureId, aUserId, aCancellationToken).ConfigureAwait(false);
            }

            if (vRealistic)
            {
                // The agreement is written first and the look after it, through the same check as any later change.
                await objLikeness!.AgreeAsync(vCharacter.CharacterId, CharacterLikenessRule.HashOf(aRequest.Picture), aRequest.Adult, aRequest.Agreed, aUserId, aCancellationToken).ConfigureAwait(false);
                await objCharacterService.UpdateAsync(vCharacter.CharacterId, new CharacterUpsertRequest
                {
                    Name = vName, Description = aRequest.Look.Trim(), Realism = CharacterRealism.Photoreal, IsRealPerson = true, IsAdult = false,
                }, aUserId, aCancellationToken).ConfigureAwait(false);
            }

            return aRequest.Voice is { } vVoice
                ? await SaveVoiceSampleAsync(vCharacter.CharacterId, aRequest.VoiceFileName ?? string.Empty, vVoice, aUserId, aCancellationToken).ConfigureAwait(false)
                : await objCharacterService.GetAsync(vCharacter.CharacterId, aUserId, aCancellationToken).ConfigureAwait(false) ?? vCharacter;
        }
        catch
        {
            // Half a character would block its own name the next time.
            await objCharacters.DeleteAsync(vCharacter.CharacterId, aUserId, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private static string? PictureEnding(byte[] aBytes)
    {
        var vBytes = aBytes.AsSpan();
        return vBytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? ".png"
            : vBytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }) ? ".jpg"
            : vBytes.Length > 12 && vBytes.StartsWith("RIFF"u8) && vBytes[8..].StartsWith("WEBP"u8) ? ".webp"
            : null;
    }

    private static double CheckVoice(string? aFileName, byte[] aBytes)
    {
        var vExtension = Path.GetExtension(aFileName ?? string.Empty).ToLowerInvariant();
        if (!VoiceSampleRules.Extensions.Contains(vExtension))
        {
            throw new ArgumentException("A voice sample must be a WAV or MP3 clip.");
        }

        if (aBytes.Length == 0 || aBytes.Length > MaxUploadBytes)
        {
            throw new ArgumentException("The voice clip is empty or too big (30 MB at most).");
        }

        var vSeconds = VoiceSampleRules.Seconds(aBytes, vExtension);
        return VoiceSampleRules.Problem(vSeconds) is { } vProblem ? throw new ArgumentException(vProblem) : vSeconds!.Value;
    }

    /// <summary>Keeps a voice clip from the Mac as the character's voice sample.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aFileName">The clip's file name (WAV or MP3).</param>
    /// <param name="aBytes">The clip.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The character with its sample.</returns>
    /// <exception cref="KeyNotFoundException">The character is not this user's.</exception>
    /// <exception cref="ArgumentException">The clip is not a WAV or MP3 of 2 to 15 seconds.</exception>
    public async Task<CharacterResponse> SaveVoiceSampleAsync(Guid aCharacterId, string aFileName, byte[] aBytes, string aUserId, CancellationToken aCancellationToken = default)
    {
        _ = await objCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That character was not found.");
        var vExtension = Path.GetExtension(aFileName ?? string.Empty).ToLowerInvariant();
        var vSeconds = CheckVoice(aFileName, aBytes);
        var vAssetId = await KeepAsync(aUserId, "audio", CharacterVoiceOrigin.RecordingModelId, $"voice{vExtension}", aBytes, aCancellationToken).ConfigureAwait(false);
        await objCharacters.SetVoiceSampleAsync(aCharacterId, vAssetId, Math.Round(vSeconds, 1), aUserId, aCancellationToken).ConfigureAwait(false);
        return (await objCharacterService.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>Has the Local voice speak a short sample for the character, and keeps it as the voice sample.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The character with its sample.</returns>
    /// <exception cref="KeyNotFoundException">The character is not this user's.</exception>
    /// <exception cref="ArgumentException">The Local voice is not available; the message says what to do.</exception>
    public async Task<CharacterResponse> SpeakVoiceSampleAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCharacter = await objCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That character was not found.");
        if (objVoice is null)
        {
            throw new ArgumentException("The Local voice is not available in this build.");
        }

        LocalVoiceSpeech vSpeech;
        try
        {
            // The address saved on Hardware and Setup, read again so the first press after a start does not ask an old one.
            await objVoice.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
            vSpeech = await objVoice.SpeakAsync(VoiceSampleRules.SampleLine(vCharacter.Name), "en", vCharacter.Name.Trim().ToLowerInvariant(), null, aCancellationToken).ConfigureAwait(false);
        }
        catch (LocalVoiceException vException)
        {
            throw new ArgumentException(vException.Message);
        }

        // The sample must be 2 to 15 seconds: a shorter one gets quiet at its end, a longer one is cut (the same fit the video program needs).
        var vWav = ClipAudio.Fit(vSpeech.Wav, VoiceSampleRules.MinSeconds, VoiceSampleRules.MaxSeconds) ?? vSpeech.Wav;
        var vSeconds = VoiceSampleRules.WavSeconds(vWav);
        if (VoiceSampleRules.Problem(vSeconds) is { } vProblem)
        {
            throw new ArgumentException(vProblem);
        }

        // Marked as spoken by TrStudio, so the safety check knows it is no real person's recording.
        var vAssetId = await KeepAsync(aUserId, "audio", CharacterVoiceOrigin.SpokenModelId, "voice.wav", vWav, aCancellationToken).ConfigureAwait(false);
        await objCharacters.SetVoiceSampleAsync(aCharacterId, vAssetId, Math.Round(vSeconds!.Value, 1), aUserId, aCancellationToken).ConfigureAwait(false);
        return (await objCharacterService.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false))!;
    }

    private async Task<Guid> KeepAsync(string aUserId, string aKind, string aModelId, string aFileName, byte[] aBytes, CancellationToken aCancellationToken)
    {
        var vAssetId = Guid.NewGuid();
        var vFolder = new string(aUserId.Select(aChar => char.IsLetterOrDigit(aChar) || aChar is '-' or '_' ? aChar : '_').ToArray());
        var vPath = await objStorage.SaveAsync(Path.Combine(vFolder, "characters", $"{vAssetId:N}{Path.GetExtension(aFileName)}"), aBytes, aCancellationToken).ConfigureAwait(false);
        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = vAssetId,
            JobId = Guid.NewGuid(),
            UserId = aUserId,
            Kind = aKind,
            StoragePath = vPath,
            ModelId = aModelId,
            ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio character library", Operation = aModelId, StaysOnThisMac = true, CreatedUtc = DateTime.UtcNow }),
            CreatedUtc = DateTime.UtcNow
        }, aCancellationToken).ConfigureAwait(false);
        return vAssetId;
    }
}

/// <summary>The request to make a character from a photo (REQ-UI-183).</summary>
public sealed class CharacterFromPhotoRequest
{
    /// <summary>The character's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The written look, clothes included; empty to fill it in.</summary>
    public string? Look { get; set; }

    /// <summary>The photo's file name (its ending says PNG, JPG or WEBP).</summary>
    public string PhotoFileName { get; set; } = string.Empty;

    /// <summary>The photo's bytes, base64.</summary>
    public string PhotoBase64 { get; set; } = string.Empty;

    /// <summary>A fixed seed, or null to make one.</summary>
    public long? Seed { get; set; }

    /// <summary>The look: the cartoon made from the photo, or photoreal, which keeps the photo itself.</summary>
    public CharacterRealism Realism { get; set; } = CharacterRealism.Stylized;

    /// <summary>The owner chose Adult for the person in the photo; needed for the realistic look.</summary>
    public bool Adult { get; set; }

    /// <summary>The owner ticked that this person agreed to the use of their likeness from this photo; needed for the realistic look.</summary>
    public bool Agreed { get; set; }
}

/// <summary>The character made from a photo and the picture job to follow.</summary>
public sealed class CharacterFromPhotoStarted
{
    /// <summary>The new character.</summary>
    public Guid CharacterId { get; set; }

    /// <summary>The keep-the-face job to follow; keep its picture with the keep route. Null for the realistic look: the photo itself is the picture.</summary>
    public Guid? JobId { get; set; }

    /// <summary>The character as saved, marked as made from a real person's photo.</summary>
    public CharacterResponse? Character { get; set; }
}

/// <summary>A finished picture to keep as it is for a new character (BRD-337), from the window or from the command line.</summary>
public sealed class CharacterAsIsRequest
{
    /// <summary>The character's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The look: clothes, hair and age.</summary>
    public string Look { get; set; } = string.Empty;

    /// <summary>The picture's bytes (PNG, JPG or WEBP), kept unchanged; the window sends them as base64.</summary>
    public byte[] Picture { get; set; } = Array.Empty<byte>();

    /// <summary>Stylized (a drawing) or photoreal.</summary>
    public CharacterRealism Realism { get; set; } = CharacterRealism.Stylized;

    /// <summary>Whether the picture is a photo of a real person.</summary>
    public bool IsRealPersonPhoto { get; set; }

    /// <summary>The owner chose Adult for the person in the photo; needed for a realistic real person.</summary>
    public bool Adult { get; set; }

    /// <summary>The owner ticked that this person agreed to the use of their likeness from this photo; needed for a realistic real person.</summary>
    public bool Agreed { get; set; }

    /// <summary>The voice clip's file name (WAV or MP3), when there is one.</summary>
    public string? VoiceFileName { get; set; }

    /// <summary>The voice clip's bytes, or null for none.</summary>
    public byte[]? Voice { get; set; }
}

/// <summary>A character of that name is in the library already; nothing was changed.</summary>
public sealed class CharacterExistsException : ArgumentException
{
    /// <summary>Initialises the exception.</summary>
    /// <param name="aName">The name.</param>
    public CharacterExistsException(string aName)
        : base($"A character called {aName} is already in Characters. Nothing was changed.")
    {
    }
}
