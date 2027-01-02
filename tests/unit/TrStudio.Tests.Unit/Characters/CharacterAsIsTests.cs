using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Cartoons;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>REQ-FN-179 (BRD-337): a finished picture is kept as it is, from the window and from the command line, and reaches the video request unchanged. All characters and files are made up.</summary>
public sealed class CharacterAsIsTests : IDisposable
{
    private readonly string objFolder = DesktopEngine.NewFolder();

    public CharacterAsIsTests() => Directory.CreateDirectory(objFolder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(objFolder, true);
        }
        catch (IOException)
        {
            // Left for the system's clean-up.
        }
    }

    /// <summary>A PNG's first bytes and then bytes of its own, so any change to the file shows.</summary>
    private static byte[] Picture(byte aSeed) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Enumerable.Range(0, 5000).Select(aIndex => (byte)(aIndex * aSeed))];

    private static byte[] Voice(int aNumber) => CartoonKit.Wav(4, aNumber);

    private string Write(string aName, byte[] aBytes)
    {
        var vPath = Path.Combine(objFolder, aName);
        File.WriteAllBytes(vPath, aBytes);
        return vPath;
    }

    [Fact(DisplayName = "REQ-FN-179 APictureAddedAsItIsReachesTheVideoRequestUnchanged")]
    public async Task APictureAddedAsItIsReachesTheVideoRequestUnchanged()
    {
        await using var vKit = await CartoonKit.StartAsync();
        using var vClient = vKit.Engine.Client(vKit.Engine.SignIn(UserRole.Creator, CartoonKit.UserId));
        foreach (var (vName, vLook, vSeed) in new[] { ("Gopi", "a boy of six, a blue shirt", (byte)3), ("Tara", "a girl of nine, a yellow frock", (byte)7) })
        {
            // What the window sends.
            var vResponse = await vClient.PostAsJsonAsync("/api/v1/characters/as-is", new { name = vName, look = vLook, picture = Picture(vSeed), realism = 1, voiceFileName = "clip.wav", voice = Voice(vSeed) });
            Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
            var vAdded = (await vResponse.Content.ReadFromJsonAsync<CharacterResponse>())!;
            Assert.Equal(4.0, vAdded.VoiceSampleSeconds);
            Assert.False(vAdded.IsAdult);
            Assert.False(vAdded.IsRealPerson);
        }

        // A clip somebody brought in may be a real person's voice, on a drawn character too: it speaks only after the consent on its card (BRD-382).
        Assert.Contains("no consent in force", (await vKit.MakeAsync(CartoonKit.TwoScenes())).Problem, StringComparison.Ordinal);
        Assert.Empty(vKit.Studio.Spoken);
        await vKit.ConsentAsync();
        var vAnswer = await vKit.MakeAsync(CartoonKit.TwoScenes());

        Assert.Equal(string.Empty, vAnswer.Problem);
        Assert.Equal(2, vKit.Studio.Clips.Count);
        Assert.Equal(Picture(3), File.ReadAllBytes(vKit.Studio.Clips[0].ReferenceImages[0]));
        var vImages = vKit.Studio.Clips[1].ReferenceImages;
        Assert.Equal(new[] { Picture(3), Picture(7) }, vImages.Take(2).Select(File.ReadAllBytes));
        Assert.Equal("location_set-0.png", Path.GetFileName(vImages[2]));
        Assert.Contains("a boy of six, a blue shirt", vKit.Studio.Clips[0].Prompt, StringComparison.Ordinal);
        // Each line is spoken from its own character's clip.
        Assert.Equal(new[] { Voice(3), Voice(7), Voice(3) }, vKit.Studio.Spoken.Select(aSpoken => aSpoken.Sample));
        // No picture model was asked and nothing was priced: there is no job at all.
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GenerationJob\""));
    }

    [Fact(DisplayName = "REQ-FN-179 ANameThatIsThereAndAWrongFileChangeNothing")]
    public async Task ANameThatIsThereAndAWrongFileChangeNothing()
    {
        await using var vKit = await CartoonKit.StartAsync();
        var vServices = vKit.Engine.Host.Services;
        var vService = vServices.GetRequiredService<CharacterPhotoService>();
        CharacterAsIsRequest Request(string aName) => new() { Name = aName, Look = "a blue shirt", Picture = Picture(3) };
        await vService.AddAsIsAsync(Request("Gopi"), CartoonKit.UserId);
        var vFiles = vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\"");

        var vAgain = await Assert.ThrowsAsync<CharacterExistsException>(() => vService.AddAsIsAsync(Request(" gopi "), CartoonKit.UserId));
        Assert.Equal("A character called gopi is already in Characters. Nothing was changed.", vAgain.Message);

        foreach (var (vChange, vWords) in new (Action<CharacterAsIsRequest>, string)[]
        {
            (aRequest => aRequest.Name = " ", "Type a name"),
            (aRequest => aRequest.Look = "", "Write the look"),
            (aRequest => aRequest.Picture = "not a picture"u8.ToArray(), "PNG, JPG or WEBP"),
            (aRequest => aRequest.Picture = [], "empty or too big"),
            (aRequest => (aRequest.VoiceFileName, aRequest.Voice) = ("a.wav", CartoonKit.Wav(1, 1)), "2 to 15 seconds"),
            (aRequest => (aRequest.VoiceFileName, aRequest.Voice) = ("a.txt", Voice(1)), "WAV or MP3")
        })
        {
            var vRequest = Request("Tara");
            vChange(vRequest);
            Assert.Contains(vWords, (await Assert.ThrowsAsync<ArgumentException>(() => vService.AddAsIsAsync(vRequest, CartoonKit.UserId))).Message, StringComparison.Ordinal);
        }

        Assert.Equal("Gopi", Assert.Single(await vServices.GetRequiredService<ICharacterRepository>().ListAsync(CartoonKit.UserId)).Name);
        Assert.Equal(vFiles, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\""));
    }

    [Fact(DisplayName = "REQ-FN-179 APhotoOfARealPersonKeepsTheRulesOfOne")]
    public async Task APhotoOfARealPersonKeepsTheRulesOfOne()
    {
        await using var vKit = await CartoonKit.StartAsync();
        var vAdded = await vKit.Engine.Host.Services.GetRequiredService<CharacterPhotoService>().AddAsIsAsync(new CharacterAsIsRequest { Name = "Gopi", Look = "a blue shirt", Picture = Picture(3), IsRealPersonPhoto = true }, CartoonKit.UserId);
        Assert.True(vAdded.IsRealPerson);
        Assert.True(vAdded.FromPhoto);
        Assert.False(vAdded.IsAdult);
        Assert.Equal(SafetyClass.RealPersonGated, vAdded.SafetyClass);
    }

    [Fact(DisplayName = "REQ-FN-179 TheCommandAddsTheCharacterOnceAndCartoonReelsUsesIt")]
    public async Task TheCommandAddsTheCharacterOnceAndCartoonReelsUsesIt()
    {
        var vLibrary = Path.Combine(objFolder, "library");
        Directory.CreateDirectory(vLibrary);
        await File.WriteAllTextAsync(Path.Combine(vLibrary, LibraryRouter.OwnerFileName), JsonSerializer.Serialize(new { CartoonKit.UserId }));
        LibraryRouter Open() => LibraryRouter.Create(new EngineHostOptions { DataFolder = vLibrary, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        async Task<(int Exit, string Line)> RunAsync(string[] aArguments, bool aOpenApp = false)
        {
            var vOut = new StringWriter();
            var vExit = await CharacterCommandHost.RunAsync(Open, aArguments, () => aOpenApp, vOut);
            return (vExit, Assert.Single(vOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)));
        }

        string[] Arguments(string aName, byte aSeed) => ["TrStudio", "--add-character", aName, "--look", "a made-up look " + aSeed, "--picture", Write(aName + ".png", Picture(aSeed)), "--voice", Write(aName + ".wav", Voice(aSeed))];

        Assert.Equal(CharacterCommandExit.Refused, (await RunAsync(Arguments("Gopi", 3), aOpenApp: true)).Exit);
        Assert.False(File.Exists(Path.Combine(vLibrary, "TrStudio.db")));

        var vFirst = await RunAsync(Arguments("Gopi", 3));
        Assert.True(vFirst.Exit == CharacterCommandExit.Added, vFirst.Line);
        Assert.Contains("exit=0 added Gopi: picture kept as it is (5008 bytes), voice clip kept (4.0 s)", vFirst.Line, StringComparison.Ordinal);
        Assert.Equal(CharacterCommandExit.Added, (await RunAsync(Arguments("Tara", 7))).Exit);

        var vAgain = await RunAsync(Arguments("Gopi", 9));
        Assert.Equal(CharacterCommandExit.AlreadyThere, vAgain.Exit);
        Assert.Contains("Nothing was changed", vAgain.Line, StringComparison.Ordinal);

        await using var vKit = await CartoonKit.StartAsync(vLibrary);
        await vKit.ConsentAsync();
        Assert.Equal(string.Empty, (await vKit.MakeAsync(CartoonKit.TwoScenes())).Problem);
        var vImages = vKit.Studio.Clips[1].ReferenceImages;
        Assert.Equal(new[] { Picture(3), Picture(7) }, vImages.Take(2).Select(File.ReadAllBytes));
        Assert.Equal(new[] { "location_set-0.png", "prop_object-0.png" }, vImages.Skip(2).Select(Path.GetFileName));
    }

    [Fact(DisplayName = "REQ-FN-179 TheCommandSaysWhatIsMissing")]
    public async Task TheCommandSaysWhatIsMissing()
    {
        var vPicture = Write("gopi.png", Picture(3));
        foreach (var (vArguments, vWords) in new[]
        {
            (new[] { "--add-character" }, "--add-character needs a value"),
            (new[] { "--add-character", "Gopi", "--picture", vPicture }, "--look is missing"),
            (new[] { "--add-character", "Gopi", "--look", "a blue shirt" }, "--picture is missing"),
            (new[] { "--add-character", "Gopi", "--look", "a blue shirt", "--picture", Path.Combine(objFolder, "none.png") }, "none.png was not found"),
            (new[] { "--add-character", "Gopi", "--look", "a blue shirt", "--picture", vPicture, "--voice" }, "--voice needs a value")
        })
        {
            var vOut = new StringWriter();
            var vExit = await CharacterCommandHost.RunAsync(() => throw new InvalidOperationException("the library must not be opened"), vArguments, () => false, vOut);
            Assert.Equal(CharacterCommandExit.CouldNotStart, vExit);
            Assert.Contains(vWords, vOut.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-179 TheMacAppMayReadTheFoldersTheCommandNames")]
    public void TheMacAppMayReadTheFoldersTheCommandNames()
    {
        foreach (var vFile in new[] { "Entitlements.plist", "Entitlements.Debug.plist" })
        {
            var vText = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "Platforms", "MacCatalyst", vFile));
            Assert.Equal(new[] { "FamilyCartoon", "Movies" }, CharacterCommand.ReadableFolders);
            Assert.Contains("<string>/FamilyCartoon/</string>", vText, StringComparison.Ordinal);
            Assert.Contains("com.apple.security.assets.movies.read-write", vText, StringComparison.Ordinal);
        }
    }
}
