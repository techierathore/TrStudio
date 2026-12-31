using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// Cartoon reels on This Mac (TechieRag) end to end, with TechieRag a stand-in that writes a clip (Codex review of 30 Dec 2026, findings 6
/// and 7): the finished reel names its true maker, and a scene whose words are heard wrong on every try is never counted as made.
/// </summary>
public sealed class CartoonTechieRagTests
{
    private int intRagClips;

    /// <summary>What the stand-in TechieRag's clips say, by clip number (from 0).</summary>
    private Func<int, string, string> objRagSays = (_, aWords) => aWords;

    private async Task<CartoonKit> StartAsync(bool aRealTara = false)
    {
        var vRag = Substitute.For<ITechieRagMedia>();
        vRag.CheckShot(Arg.Any<TechieRagShot>()).Returns((string?)null);
        vRag.CheckOnDisk(Arg.Any<TechieRagModel>()).Returns((string?)null);
        vRag.MakeShotAsync(Arg.Any<TechieRagShot>(), Arg.Any<string>(), Arg.Any<IProgress<TechieRagStatus>?>(), Arg.Any<CancellationToken>()).Returns(async aCall =>
        {
            var vShot = aCall.Arg<TechieRagShot>();
            var vNumber = Interlocked.Increment(ref intRagClips);
            await File.WriteAllTextAsync(vShot.OutputPath, $"clip rag {vNumber}");
            return new TechieRagStatus("rag", "x", "done", "Ready.", FilePath: vShot.OutputPath, Seconds: 60);
        });
        var vKit = await CartoonKit.StartAsync(aConfigure: aServices => aServices.Replace(ServiceDescriptor.Singleton(vRag)));
        vKit.Studio.ClipSays = (_, aWords) => objRagSays(intRagClips - 1, aWords);
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock", aReal: aRealTara);
        return vKit;
    }

    private static async Task<CartoonAnswer> MakeOnRagAsync(CartoonKit aKit)
    {
        var vAnswer = await aKit.Maker.MakeAsync(new CartoonMakeRequest(null, CartoonKit.TwoScenes(), "kite.json", Cartoon: true, TechieRag: true), CartoonKit.UserId);
        await aKit.Maker.IdleAsync();
        return vAnswer;
    }

    [Fact(DisplayName = "REQ-RAG-013 a finished TechieRag reel is kept as made by TechieRag, not by ComfyUI")]
    public async Task TheReelNamesItsTrueMaker()
    {
        await using var vKit = await StartAsync();

        await MakeOnRagAsync(vKit);

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Equal(2, intRagClips);
        var vAsset = await vKit.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(vReel.VideoAssetId!.Value, CartoonKit.UserId);
        Assert.Equal(TechieRagModels.ShotId, vAsset!.ModelId);
        Assert.Contains("TechieRag", vAsset.ProvenanceJson, StringComparison.Ordinal);
        Assert.DoesNotContain("ComfyUI film shots", vAsset.ProvenanceJson, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-RAG-013 a scene heard wrong on every TechieRag try is named, kept for a look and offered again; the reel is not Ready")]
    public async Task AWrongSceneIsNeverCountedAsMade()
    {
        await using var vKit = await StartAsync();
        // Scene 2's clips (the second and later TechieRag clips) say other words.
        objRagSays = (aClip, aWords) => aClip == 0 ? aWords : "बिल्कुल अलग शब्द हैं ये";

        var vAnswer = await MakeOnRagAsync(vKit);

        var vReel = await vKit.OnlyAsync();
        Assert.NotEqual(CartoonStates.Ready, vReel.State);
        Assert.Null(vReel.VideoAssetId);
        Assert.Equal(CartoonStates.Done, vReel.Scenes[0].State);
        Assert.NotEqual(CartoonStates.Done, vReel.Scenes[1].State);
        Assert.Contains("Scene 2", vReel.Message, StringComparison.Ordinal);
        Assert.Contains("Make this scene again", vReel.Message, StringComparison.Ordinal);
        Assert.Contains("kept to look at", vReel.Scenes[1].Note, StringComparison.Ordinal);
        Assert.Equal(1 + CartoonMaker.Tries, intRagClips);
        Assert.Empty(vKit.Composer.Calls);
    }

    [Fact(DisplayName = "REQ-RAG-013 a scene made again that is heard wrong on every try keeps the earlier finished video")]
    public async Task ARemadeWrongSceneKeepsTheEarlierVideo()
    {
        await using var vKit = await StartAsync();
        await MakeOnRagAsync(vKit);
        var vFirst = await vKit.OnlyAsync();
        Assert.True(vFirst.State == CartoonStates.Ready, vFirst.Message);
        objRagSays = (_, _) => "बिल्कुल अलग शब्द हैं ये";

        await vKit.Maker.AgainAsync(vFirst.Id, 1, "Gopi must look up", CartoonKit.UserId, aTechieRag: true);
        await vKit.Maker.IdleAsync();

        var vReel = await vKit.OnlyAsync();
        Assert.Equal(vFirst.VideoAssetId, vReel.VideoAssetId);
        Assert.NotEqual(CartoonStates.Ready, vReel.State);
        Assert.NotEqual(CartoonStates.Done, vReel.Scenes[0].State);
        Assert.Contains("Scene 1", vReel.Message, StringComparison.Ordinal);
        Assert.Contains("old video is kept", vReel.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-212 a TechieRag cartoon with a real person heard and no voice consent is refused before any line is spoken")]
    public async Task TheCheckComesBeforeTheFirstSound()
    {
        await using var vKit = await StartAsync(aRealTara: true);

        await MakeOnRagAsync(vKit);

        var vReel = await vKit.OnlyAsync();
        Assert.NotEqual(CartoonStates.Ready, vReel.State);
        Assert.Contains("Tara", vReel.Message, StringComparison.Ordinal);
        Assert.Contains("consent", vReel.Message, StringComparison.Ordinal);
        Assert.Empty(vKit.Studio.Spoken);
        Assert.Equal(0, intRagClips);
    }

    [Fact(DisplayName = "REQ-RAG-013 made-up characters whose voices TrStudio spoke still make a TechieRag cartoon with no new question")]
    public async Task MadeUpCharactersNeedNoQuestion()
    {
        await using var vKit = await StartAsync();

        await MakeOnRagAsync(vKit);

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
    }
}
