using Bunit;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Characters;

/// <summary>
/// Fifth check of 31 Dec 2026, point 3: Character library's Voice sample card is the place to give voice consent for exactly this character
/// and this recording. The card talks to the real in-process engine, so the records are read back from the database: no clone, no job,
/// no face consent. No browser and no app window.
/// </summary>
public sealed class VoiceConsentPanelTests
{
    private const string UserId = "user-a";

    [Fact(DisplayName = "REQ-UI-212 the Voice sample card gives voice consent for this character and recording, shows the date and Withdraw, and makes no clone and no face consent")]
    public async Task ConsentThenWithdraw()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("This person agreed that I use their voice", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=alert-voice-consent-saved]")), TimeSpan.FromSeconds(5));
        Assert.Contains(DateTime.Now.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), vCard.Find("[data-testid=text-voice-consent-given]").TextContent, StringComparison.Ordinal);
        Assert.Null(await vKit.RefusalAsync());
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"VoiceConsentEvidence\""));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"ConsentEvidence\" WHERE \"Modality\" = 'Face'"));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"GenerationJob\""));
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"VoiceClone\""));

        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-withdraw-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-UI-212 a replaced recording starts without consent, and Save checks the recording still belongs to the character")]
    public async Task AReplacementStartsWithoutConsent()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.RecordingModelId, aAdult: true);
        var vCard = vKit.Render();
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));

        await vKit.ReplaceAsync();
        var vStale = vKit.Render(vKit.OldRecording);
        vStale.WaitForAssertion(() => Assert.NotEmpty(vStale.FindAll("[data-testid=text-voice-consent-changed]")), TimeSpan.FromSeconds(5));
        var vFresh = vKit.Render();

        vFresh.WaitForAssertion(() => Assert.NotEmpty(vFresh.FindAll("[data-testid=btn-save-voice-consent]")), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-UI-212 a name in Hindi letters gets voice consent on the card; a child asks the parent or guardian")]
    public async Task AHindiNameAndAChild()
    {
        await using var vKit = await Kit.StartAsync("मीरा", CharacterVoiceOrigin.RecordingModelId, aAdult: false);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("I am the parent or guardian and agree", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=check-voice-consent]").Change(true));
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-save-voice-consent]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-consent-given]")), TimeSpan.FromSeconds(5));
        Assert.Null(await vKit.RefusalAsync());
    }

    [Fact(DisplayName = "REQ-UI-212 an old recording of unknown origin says so, and \"TrStudio made this voice\" marks it made here; nothing decides that by itself")]
    public async Task AnUnknownOriginCanBeMarkedMadeHere()
    {
        await using var vKit = await Kit.StartAsync("Mira", CharacterVoiceOrigin.UploadedModelId, aAdult: true);
        var vCard = vKit.Render();

        vCard.WaitForAssertion(() => Assert.Contains("We cannot tell whether this is a real person's voice", vCard.Markup, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotNull(await vKit.RefusalAsync());
        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-voice-made-here]").Click());

        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=text-voice-made-here]")), TimeSpan.FromSeconds(5));
        Assert.Null(await vKit.RefusalAsync());
        Assert.Equal(0, vKit.Count("SELECT COUNT(*) FROM \"ConsentEvidence\""));
    }

    /// <summary>The engine with one character and its recording, and the card rendered against it.</summary>
    private sealed class Kit : IAsyncDisposable
    {
        private readonly BunitContext objContext = new();

        private Kit(DesktopEngine aEngine) => Engine = aEngine;

        public DesktopEngine Engine { get; }

        public Character Character { get; private set; } = null!;

        public Guid OldRecording { get; private set; }

        public static async Task<Kit> StartAsync(string aName, string aVoiceModel, bool aAdult)
        {
            var vKit = new Kit(await DesktopEngine.StartAsync());
            vKit.objContext.JSInterop.Mode = JSRuntimeMode.Loose;
            var vToken = vKit.Engine.SignIn(UserRole.Creator, UserId);
            var vFactory = Substitute.For<IHttpClientFactory>();
            vFactory.CreateClient(Arg.Any<string>()).Returns(_ => vKit.Engine.Client(vToken));
            vKit.objContext.Services.AddSingleton(vFactory);
            vKit.objContext.Services.AddTrBlazeUIPrimitives();
            var vRecording = await vKit.AssetAsync(aVoiceModel);
            vKit.Character = new Character
            {
                CharacterId = Guid.NewGuid(), UserId = UserId, Name = aName, Description = "a made-up person", Realism = CharacterRealism.Stylized, IsAdult = aAdult,
                ReferenceAssetsJson = "[]", VoiceSampleAssetId = vRecording, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            };
            await vKit.Engine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(vKit.Character);
            return vKit;
        }

        public IRenderedComponent<VoiceConsentPanel> Render(Guid? aRecording = null) => objContext.Render<VoiceConsentPanel>(aParameters => aParameters
            .Add(aPanel => aPanel.CharacterId, Character.CharacterId)
            .Add(aPanel => aPanel.RecordingId, aRecording ?? Character.VoiceSampleAssetId));

        public async Task ReplaceAsync()
        {
            OldRecording = Character.VoiceSampleAssetId!.Value;
            var vNew = await AssetAsync(CharacterVoiceOrigin.RecordingModelId);
            await Engine.Host.Services.GetRequiredService<ICharacterRepository>().SetVoiceSampleAsync(Character.CharacterId, vNew, 4, UserId);
            Character.VoiceSampleAssetId = vNew;
        }

        public Task<string?> RefusalAsync() => Engine.Host.Services.GetRequiredService<TechieRagSafety>().RefusalAsync(
            new TechieRagAsk(UserId, TechieRagModels.ShotId, GenerationTaskType.ImageToVideo, "Picture 1 says: \"Namaste\"") { SpeakerCharacters = [Character.CharacterId] }, CancellationToken.None);

        public long Count(string aSql)
        {
            using var vConnection = Engine.OpenDatabase();
            using var vCommand = vConnection.CreateCommand();
            vCommand.CommandText = aSql;
            return Convert.ToInt64(vCommand.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }

        private async Task<Guid> AssetAsync(string aModel)
        {
            await Task.Delay(15);
            var vId = Guid.NewGuid();
            var vPath = Path.Combine(Engine.Folder, vId.ToString("N") + ".wav");
            await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
            await Engine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vId, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = aModel, CreatedUtc = DateTime.UtcNow,
            });
            return vId;
        }

        public async ValueTask DisposeAsync()
        {
            await objContext.DisposeAsync();
            await Engine.DisposeAsync();
            SqliteConnection.ClearAllPools();
        }
    }
}
