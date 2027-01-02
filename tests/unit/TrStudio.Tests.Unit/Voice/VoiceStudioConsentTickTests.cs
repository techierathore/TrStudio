using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.InProcess;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Voice;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// Review of 31 Dec 2026, point 3: on Voice studio the consent tick belongs to one recording. Another recording in its place starts without it,
/// also when the new file has the same name. The real page against the real in-process engine; no browser and no window.
/// </summary>
public sealed class VoiceStudioConsentTickTests
{
    [Theory(DisplayName = "REQ-UI-212 replacing the recording on Clone a voice clears the consent tick, also when the new file has the same name")]
    [InlineData("ravi.wav", "meera.wav")]
    [InlineData("ravi.wav", "ravi.wav")]
    public async Task AReplacedRecordingClearsTheTick(string aFirst, string aSecond)
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vPage = Open(vContext, vEngine);
        Upload(vPage, aFirst, "one");
        await ChooseAsync(vPage, "someone");
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=field-this-is-a-synthetic-char]").Click());
        vPage.WaitForAssertion(() => Assert.False(CloneButton(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));

        Upload(vPage, aSecond, "two");

        vPage.WaitForAssertion(() => Assert.Contains("Attached: " + aSecond, vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.True(CloneButton(vPage).HasAttribute("disabled"), "the clone waits for a new consent");
        Assert.Contains("blocked until consent", CloneButton(vPage).TextContent, StringComparison.Ordinal);
        vPage.WaitForAssertion(() => Assert.False(Owner(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));
        Assert.Equal(string.Empty, Owner(vPage).GetAttribute("value") ?? string.Empty);
        Assert.True(Tick(vPage).HasAttribute("disabled"), "the new recording's person is asked for again");
    }

    /// <summary>Second review of 31 Dec 2026: a file name cannot say whose voice it is, so the page asks before the tick can be given.</summary>
    [Fact(DisplayName = "REQ-UI-030 Clone a voice asks whose voice the recording is before the tick; Not chosen yet cannot be ticked, under 18 has the parent's words, an adult and someone else their own")]
    public async Task TheConsentAsksWhoseVoiceItIs()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vTara = await CharacterAsync(vEngine, "Tara", CharacterAge.Adult);
        var vChintu = await CharacterAsync(vEngine, "Chintu", CharacterAge.Under18);
        var vRavi = await CharacterAsync(vEngine, "Ravi", CharacterAge.NotChosen);
        var vPage = Open(vContext, vEngine);
        Upload(vPage, "tara.wav", "one");
        vPage.WaitForAssertion(() => Assert.Equal(5, Owner(vPage).QuerySelectorAll("option").Length), TimeSpan.FromSeconds(5));
        Assert.True(Tick(vPage).HasAttribute("disabled"), "nobody is chosen yet, whatever the file is called");

        await ChooseAsync(vPage, vRavi);
        Assert.True(Tick(vPage).HasAttribute("disabled"));
        Assert.Contains("First choose Adult or Under 18", vPage.Find("[data-testid=text-clone-choose-age]").TextContent, StringComparison.Ordinal);

        await ChooseAsync(vPage, vChintu);
        Assert.False(Tick(vPage).HasAttribute("disabled"));
        Assert.Contains("I am the parent or guardian and agree", vPage.Find("[data-testid=text-clone-consent]").TextContent, StringComparison.Ordinal);
        await vPage.InvokeAsync(() => Tick(vPage).Click());
        vPage.WaitForAssertion(() => Assert.False(CloneButton(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));

        await ChooseAsync(vPage, vTara);
        Assert.True(CloneButton(vPage).HasAttribute("disabled"), "another person starts without the tick");
        Assert.DoesNotContain("parent", vPage.Find("[data-testid=text-clone-consent]").TextContent, StringComparison.Ordinal);
        await vPage.InvokeAsync(() => Tick(vPage).Click());
        await vPage.InvokeAsync(() => CloneButton(vPage).Click());

        vPage.WaitForAssertion(() => Assert.DoesNotContain("Attached: tara.wav", vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        var vHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("one"u8));
        Assert.Equal(1L, vEngine.Scalar($"SELECT COUNT(*) FROM \"VoiceConsentEvidence\" WHERE \"SubjectReference\" = 'character:{vTara}#sound:{vHash}'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceClone\" WHERE \"IsRealPerson\" = 1"));
    }

    [Fact(DisplayName = "REQ-UI-212 replacing the recording on Clone a voice also clears \"synthetic\", so a real recording never goes through on the first one's word")]
    public async Task AReplacedRecordingClearsTheSyntheticTick()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vPage = Open(vContext, vEngine);
        Upload(vPage, "robot.wav", "one");
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=field-4]").Click());
        vPage.WaitForAssertion(() => Assert.False(CloneButton(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));

        Upload(vPage, "ravi.wav", "two");

        vPage.WaitForAssertion(() => Assert.Contains("Attached: ravi.wav", vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.True(CloneButton(vPage).HasAttribute("disabled"), "the clone asks whose voice the new recording is");
    }

    [Fact(DisplayName = "REQ-UI-212 after a synthetic voice was cloned the next recording starts without \"synthetic\"")]
    public async Task TheNextRecordingAfterACloneStartsFresh()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vPage = Open(vContext, vEngine);
        Upload(vPage, "robot.wav", "one");
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=field-4]").Click());
        vPage.WaitForAssertion(() => Assert.False(CloneButton(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));
        await vPage.InvokeAsync(() => CloneButton(vPage).Click());
        vPage.WaitForAssertion(() => Assert.DoesNotContain("Attached: robot.wav", vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));

        Upload(vPage, "ravi.wav", "two");

        vPage.WaitForAssertion(() => Assert.Contains("Attached: ravi.wav", vPage.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.True(CloneButton(vPage).HasAttribute("disabled"), "the clone asks whose voice the new recording is");
    }

    /// <summary>Third review of 31 Dec 2026: the page read the file name and "synthetic" only after the consent request had come back.</summary>
    [Fact(DisplayName = "REQ-UI-030 what stands on Clone a voice when Create clone is pressed is what is sent, and nothing can be changed meanwhile")]
    public async Task TheCloneIsWhatStoodThereAtTheClick()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        await using var vContext = new BunitContext();
        var vTara = await CharacterAsync(vEngine, "Tara", CharacterAge.Adult);
        var vHeld = new HeldConsent();
        var vPage = Open(vContext, vEngine, vHeld);
        Upload(vPage, "tara.wav", "one");
        await ChooseAsync(vPage, vTara);
        await vPage.InvokeAsync(() => Tick(vPage).Click());
        vPage.WaitForAssertion(() => Assert.False(CloneButton(vPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));
        var vClick = vPage.InvokeAsync(() => CloneButton(vPage).Click());
        await vHeld.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var vLocks = new[]
        {
            ("the recording", vPage.FindComponent<TrBlazeUI.Components.FileUpload.FileUpload>().Instance.Disabled),
            ("synthetic", vPage.Find("[data-testid=field-4]").HasAttribute("disabled")),
            ("the person", Owner(vPage).HasAttribute("disabled")),
            ("the consent", Tick(vPage).HasAttribute("disabled")),
            ("the button", CloneButton(vPage).HasAttribute("disabled")),
        };

        // Past the locks, straight into the page: a change that slips in must not reach the request either.
        await vPage.InvokeAsync(() => vPage.FindComponents<TrBlazeUI.Components.Checkbox.Checkbox>().Single(aOne => aOne.Instance.Id == "clone-synthetic").Instance.CheckedChanged.InvokeAsync(true));
        Upload(vPage, "other.wav", "two");
        vHeld.Release.SetResult();
        await vClick;
        vPage.WaitForAssertion(() => Assert.NotNull(vHeld.Clone), TimeSpan.FromSeconds(10));

        Assert.Equal("tara", vHeld.Clone!.VoiceName);
        Assert.Equal("sample:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("one"u8)), vHeld.Clone.SampleReference);
        Assert.True(vHeld.Clone.IsRealPerson, "the clone keeps the real person it was pressed for");
        Assert.Equal(Guid.Parse(vTara), vHeld.Clone.CharacterId);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("one"u8)), vHeld.Clone.RecordingHash);
        Assert.Equal(string.Empty, string.Join(", ", vLocks.Where(aOne => !aOne.Item2).Select(aOne => aOne.Item1)));
        vPage.WaitForAssertion(() => Assert.False(vPage.FindComponent<TrBlazeUI.Components.FileUpload.FileUpload>().Instance.Disabled), TimeSpan.FromSeconds(5));
    }

    /// <summary>Holds the consent request until it is released, and keeps the clone request that follows.</summary>
    private sealed class HeldConsent : DelegatingHandler
    {
        public TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TrStudio.Models.Contracts.VoiceCloneRequest? Clone { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (vPath.EndsWith("/voice/consent", StringComparison.Ordinal))
            {
                Arrived.TrySetResult();
                await Release.Task;
            }
            else if (vPath.EndsWith("/voice/clone", StringComparison.Ordinal))
            {
                Clone = System.Text.Json.JsonSerializer.Deserialize<TrStudio.Models.Contracts.VoiceCloneRequest>(await aRequest.Content!.ReadAsStringAsync(aCancellationToken), System.Text.Json.JsonSerializerOptions.Web);
            }

            return await base.SendAsync(aRequest, aCancellationToken);
        }
    }

    private static AngleSharp.Dom.IElement Tick(IRenderedComponent<VoiceStudio> aPage) => aPage.Find("[data-testid=field-this-is-a-synthetic-char]");

    private static AngleSharp.Dom.IElement Owner(IRenderedComponent<VoiceStudio> aPage) => aPage.Find("[data-testid=select-clone-voice-of]");

    /// <summary>Chooses whose voice the recording is: a character's id, or "someone".</summary>
    private static async Task ChooseAsync(IRenderedComponent<VoiceStudio> aPage, string aOwner)
    {
        aPage.WaitForAssertion(() => Assert.False(Owner(aPage).HasAttribute("disabled")), TimeSpan.FromSeconds(5));
        await aPage.InvokeAsync(() => Owner(aPage).Change(aOwner));
    }

    private static async Task<string> CharacterAsync(DesktopEngine aEngine, string aName, CharacterAge aAge)
    {
        var vId = Guid.NewGuid();
        await aEngine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
        {
            CharacterId = vId, UserId = "user-a", Name = aName, Realism = CharacterRealism.Stylized, AgeChoice = aAge, ReferenceAssetsJson = "[]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        });
        return vId.ToString("D");
    }

    private static AngleSharp.Dom.IElement CloneButton(IRenderedComponent<VoiceStudio> aPage) => aPage.Find("[data-testid=btn-create-clone-blocked-until-c]");

    private static void Upload(IRenderedComponent<VoiceStudio> aPage, string aName, string aContent)
        => aPage.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(aContent, aName, null, "audio/wav"));

    private static IRenderedComponent<VoiceStudio> Open(BunitContext aContext, DesktopEngine aEngine, HeldConsent? aHeld = null)
    {
        aContext.JSInterop.Mode = JSRuntimeMode.Loose;
        var vToken = aEngine.SignIn(UserRole.Creator, "user-a");
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => aEngine.Client(vToken));
        if (aHeld is not null)
        {
            aHeld.InnerHandler = new InProcessEngineHandler(aEngine.Host);
            vFactory.CreateClient(Arg.Any<string>()).Returns(_ =>
            {
                var vClient = new HttpClient(aHeld, disposeHandler: false) { BaseAddress = InProcessEngineHandler.BaseAddress };
                vClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", vToken);
                return vClient;
            });
        }

        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        aContext.Services.AddSingleton(vFactory);
        aContext.Services.AddSingleton(vSession);
        aContext.Services.AddScoped<ToastService>();
        aContext.Services.AddTrBlazeUIPrimitives();
        var vPage = aContext.Render<VoiceStudio>();
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=voice-clone-upload]")), TimeSpan.FromSeconds(10));
        return vPage;
    }
}
