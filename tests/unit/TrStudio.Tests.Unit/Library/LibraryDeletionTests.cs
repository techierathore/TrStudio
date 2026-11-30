using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Domain.Library;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Library;

/// <summary>
/// REQ-FN-136: Delete removes the rows and the files, only for the signed-in user, in a temp library folder
/// (never the owner's library). REQ-UI-157: the library size is the sum of the files under the folder.
/// </summary>
public class LibraryDeletionTests
{
    private const string Me = "user-me";
    private const string Other = "user-other";

    private sealed class Rig
    {
        public required string Folder { get; init; }
        public required AssetRepository Assets { get; init; }
        public required CharacterRepository Characters { get; init; }
        public required CharacterBibleRepository Bible { get; init; }
        public required PresetRepository Presets { get; init; }
        public required ComparisonStore Comparisons { get; init; }
        public required LibraryDeletionService Service { get; init; }

        /// <summary>Writes a stored file and its row, as a finished job would.</summary>
        public async Task<GeneratedAsset> AddAssetAsync(string aUserId, string aName)
        {
            var vPath = Path.Combine(Folder, "assets", aUserId, aName);
            Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
            await File.WriteAllBytesAsync(vPath, new byte[] { 1, 2, 3, 4 });
            var vThumb = vPath + ".png";
            await File.WriteAllBytesAsync(vThumb, new byte[] { 9 });
            await File.WriteAllBytesAsync(vPath + ".thumb.jpg", new byte[] { 8 });
            var vAsset = new GeneratedAsset
            {
                AssetId = Guid.NewGuid(), JobId = Guid.NewGuid(), UserId = aUserId, Kind = "image",
                StoragePath = vPath, ThumbnailPath = vThumb, ModelId = "m", CreatedUtc = DateTime.UtcNow
            };
            await Assets.InsertAsync(vAsset);
            return vAsset;
        }

        public async Task<Character> AddCharacterAsync(string aUserId, params string[] aRefs)
        {
            var vCharacter = new Character
            {
                CharacterId = Guid.NewGuid(), UserId = aUserId, Name = "Mira", Realism = CharacterRealism.Stylized,
                SafetyClass = SafetyClass.SyntheticDefault, ReferenceAssetsJson = JsonSerializer.Serialize(aRefs),
                CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow
            };
            await Characters.InsertAsync(vCharacter);
            return vCharacter;
        }
    }

    private static Rig Build()
    {
        var vFolder = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vDatabase = Path.Combine(vFolder, "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vDatabase);
        var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [LocalStoreOptions.DatabasePathKey] = vDatabase,
            ["Storage:AssetsRoot"] = Path.Combine(vFolder, "assets")
        }).Build();
        var vFactory = new DbConnectionFactory(vConfiguration);
        var vAssets = new AssetRepository(vFactory);
        var vCharacters = new CharacterRepository(vFactory);
        var vBible = new CharacterBibleRepository(vFactory);
        var vPresets = new PresetRepository(vFactory);
        var vComparisons = new ComparisonStore(vFactory);

        // The notes service also clears the search index; here it works straight on the notes table.
        var vBibleService = Substitute.For<ICharacterBibleService>();
        vBibleService.ListEntriesAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async aCall =>
            (IReadOnlyList<CharacterBibleEntryResponse>?)(await vBible.ListAsync(aCall.ArgAt<Guid>(0), aCall.ArgAt<string>(1)))
                .Select(aEntry => new CharacterBibleEntryResponse { EntryId = aEntry.EntryId, CharacterId = aEntry.CharacterId }).ToList());
        vBibleService.DeleteEntryAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async aCall =>
        {
            await vBible.DeleteAsync(aCall.ArgAt<Guid>(0), aCall.ArgAt<string>(1));
            return true;
        });

        var vService = new LibraryDeletionService(vAssets, vCharacters, vBibleService, vPresets, vComparisons,
            new LocalAssetStorage(vConfiguration), NullLogger<LibraryDeletionService>.Instance);
        return new Rig { Folder = vFolder, Assets = vAssets, Characters = vCharacters, Bible = vBible, Presets = vPresets, Comparisons = vComparisons, Service = vService };
    }

    private static ComparisonRow Comparison(string aUserId) => new()
    {
        ComparisonId = Guid.NewGuid(), UserId = aUserId, Kind = "pictures", Prompt = "a fox", TotalUsd = 0.1m, CreatedUtc = DateTime.UtcNow
    };

    private static ComparisonSlotRow Slot(Guid aComparisonId, string aSlot, Guid? aAssetId) => new()
    {
        ComparisonId = aComparisonId, Slot = aSlot, ModelId = "m", ModelName = "M", AssetId = aAssetId, State = "Done", StartedUtc = DateTime.UtcNow
    };

    /// <summary>REQ-FN-136: deleting a Gallery item removes its row and its stored file, preview and cache.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteGalleryAssetRemovesRowAndFiles")]
    public async Task REQ_FN_136_DeleteGalleryAssetRemovesRowAndFiles()
    {
        var vRig = Build();
        var vAsset = await vRig.AddAssetAsync(Me, "a.png");

        Assert.True(await vRig.Service.DeleteAssetAsync(vAsset.AssetId, Me));

        Assert.Null(await vRig.Assets.GetAsync(vAsset.AssetId, Me));
        Assert.False(File.Exists(vAsset.StoragePath));
        Assert.False(File.Exists(vAsset.ThumbnailPath!));
        Assert.False(File.Exists(vAsset.StoragePath + ".thumb.jpg"));
    }

    /// <summary>REQ-FN-136: another user's item is not found, and nothing of it is touched.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteAssetOfAnotherUserChangesNothing")]
    public async Task REQ_FN_136_DeleteAssetOfAnotherUserChangesNothing()
    {
        var vRig = Build();
        var vAsset = await vRig.AddAssetAsync(Other, "b.png");

        Assert.False(await vRig.Service.DeleteAssetAsync(vAsset.AssetId, Me));

        Assert.NotNull(await vRig.Assets.GetAsync(vAsset.AssetId, Other));
        Assert.True(File.Exists(vAsset.StoragePath));
    }

    /// <summary>REQ-FN-136: a file outside the library folder is never deleted, even when a row points at it.</summary>
    [Fact(DisplayName = "REQ-FN-136 FileOutsideLibraryFolderIsKept")]
    public async Task REQ_FN_136_FileOutsideLibraryFolderIsKept()
    {
        var vRig = Build();
        var vOutside = Path.Combine(TestTemp.Root, "outside-" + Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(vOutside, new byte[] { 1 });
        var vAsset = new GeneratedAsset { AssetId = Guid.NewGuid(), JobId = Guid.NewGuid(), UserId = Me, StoragePath = vOutside, ModelId = "m", CreatedUtc = DateTime.UtcNow };
        await vRig.Assets.InsertAsync(vAsset);

        Assert.True(await vRig.Service.DeleteAssetAsync(vAsset.AssetId, Me));

        Assert.Null(await vRig.Assets.GetAsync(vAsset.AssetId, Me));
        Assert.True(File.Exists(vOutside));
        File.Delete(vOutside);
    }

    /// <summary>REQ-FN-136: the confirmation can say which character uses the item; deleting leaves that character without a picture.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteAssetUsedAsCharacterPictureLeavesCharacterWithoutIt")]
    public async Task REQ_FN_136_DeleteAssetUsedAsCharacterPictureLeavesCharacterWithoutIt()
    {
        var vRig = Build();
        var vAsset = await vRig.AddAssetAsync(Me, "face.png");
        var vCharacter = await vRig.AddCharacterAsync(Me, vAsset.AssetId.ToString("D"), "https://example.test/x.png");

        var vUse = await vRig.Service.AssetUseAsync(vAsset.AssetId, Me);
        Assert.Equal(new[] { "Mira" }, vUse!.CharacterNames);

        await vRig.Service.DeleteAssetAsync(vAsset.AssetId, Me);

        var vAfter = await vRig.Characters.GetAsync(vCharacter.CharacterId, Me);
        Assert.Equal(new[] { "https://example.test/x.png" }, JsonSerializer.Deserialize<string[]>(vAfter!.ReferenceAssetsJson));
    }

    /// <summary>REQ-FN-136: deleting a character removes the row, its Bible notes and its reference file; its picture stays in the Gallery.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteCharacterRemovesNotesAndReferenceFilesButKeepsPicture")]
    public async Task REQ_FN_136_DeleteCharacterRemovesNotesAndReferenceFilesButKeepsPicture()
    {
        var vRig = Build();
        var vPicture = await vRig.AddAssetAsync(Me, "face.png");
        var vReferenceFile = Path.Combine(vRig.Folder, "assets", Me, "ref.png");
        await File.WriteAllBytesAsync(vReferenceFile, new byte[] { 5 });
        var vCharacter = await vRig.AddCharacterAsync(Me, vPicture.AssetId.ToString("D"), vReferenceFile);
        await vRig.Bible.InsertAsync(new CharacterBibleEntry { EntryId = Guid.NewGuid(), CharacterId = vCharacter.CharacterId, UserId = Me, Title = "Voice", Content = "calm", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow });

        Assert.True(await vRig.Service.DeleteCharacterAsync(vCharacter.CharacterId, Me));

        Assert.Null(await vRig.Characters.GetAsync(vCharacter.CharacterId, Me));
        Assert.Empty(await vRig.Bible.ListAsync(vCharacter.CharacterId, Me));
        Assert.False(File.Exists(vReferenceFile));
        Assert.NotNull(await vRig.Assets.GetAsync(vPicture.AssetId, Me));
        Assert.True(File.Exists(vPicture.StoragePath));
    }

    /// <summary>REQ-FN-136: another user's character cannot be deleted.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteCharacterOfAnotherUserChangesNothing")]
    public async Task REQ_FN_136_DeleteCharacterOfAnotherUserChangesNothing()
    {
        var vRig = Build();
        var vCharacter = await vRig.AddCharacterAsync(Other);

        Assert.False(await vRig.Service.DeleteCharacterAsync(vCharacter.CharacterId, Me));

        Assert.NotNull(await vRig.Characters.GetAsync(vCharacter.CharacterId, Other));
    }

    /// <summary>REQ-FN-136: deleting a preset removes the row, and only for its owner.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeletePresetRemovesRowOnlyForOwner")]
    public async Task REQ_FN_136_DeletePresetRemovesRowOnlyForOwner()
    {
        var vRig = Build();
        var vPreset = new Preset { PresetId = Guid.NewGuid(), UserId = Me, Type = "prompt", Name = "p", Content = "c", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow };
        await vRig.Presets.InsertAsync(vPreset);

        Assert.False(await vRig.Service.DeletePresetAsync(vPreset.PresetId, Other));
        Assert.NotNull(await vRig.Presets.GetAsync(vPreset.PresetId, Me));

        Assert.True(await vRig.Service.DeletePresetAsync(vPreset.PresetId, Me));
        Assert.Null(await vRig.Presets.GetAsync(vPreset.PresetId, Me));
    }

    /// <summary>REQ-FN-136: deleting a comparison removes its rows and the result files nothing else shows, and keeps a result a character shows.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteComparisonRemovesResultsExceptThoseStillShown")]
    public async Task REQ_FN_136_DeleteComparisonRemovesResultsExceptThoseStillShown()
    {
        var vRig = Build();
        var vOwn = await vRig.AddAssetAsync(Me, "own.png");
        var vShared = await vRig.AddAssetAsync(Me, "shared.png");
        await vRig.AddCharacterAsync(Me, vShared.AssetId.ToString("D"));
        var vRow = Comparison(Me);
        await vRig.Comparisons.InsertAsync(vRow, new[] { Slot(vRow.ComparisonId, "A", vOwn.AssetId), Slot(vRow.ComparisonId, "B", vShared.AssetId) });

        Assert.True(await vRig.Service.DeleteComparisonAsync(vRow.ComparisonId, Me));

        Assert.Null(await vRig.Comparisons.GetAsync(vRow.ComparisonId, Me));
        Assert.Empty(await vRig.Comparisons.SlotsAsync(vRow.ComparisonId));
        Assert.Null(await vRig.Assets.GetAsync(vOwn.AssetId, Me));
        Assert.False(File.Exists(vOwn.StoragePath));
        Assert.NotNull(await vRig.Assets.GetAsync(vShared.AssetId, Me));
        Assert.True(File.Exists(vShared.StoragePath));
    }

    /// <summary>REQ-FN-136: another user's comparison is not found and keeps its results.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteComparisonOfAnotherUserChangesNothing")]
    public async Task REQ_FN_136_DeleteComparisonOfAnotherUserChangesNothing()
    {
        var vRig = Build();
        var vAsset = await vRig.AddAssetAsync(Other, "x.png");
        var vRow = Comparison(Other);
        await vRig.Comparisons.InsertAsync(vRow, new[] { Slot(vRow.ComparisonId, "A", vAsset.AssetId) });

        Assert.False(await vRig.Service.DeleteComparisonAsync(vRow.ComparisonId, Me));

        Assert.NotNull(await vRig.Comparisons.GetAsync(vRow.ComparisonId, Other));
        Assert.True(File.Exists(vAsset.StoragePath));
    }

    /// <summary>REQ-FN-136: a Gallery item a saved comparison shows is marked as deleted there, so the comparison still opens.</summary>
    [Fact(DisplayName = "REQ-FN-136 DeleteAssetMarksComparisonSlotAsDeleted")]
    public async Task REQ_FN_136_DeleteAssetMarksComparisonSlotAsDeleted()
    {
        var vRig = Build();
        var vAsset = await vRig.AddAssetAsync(Me, "c.png");
        var vRow = Comparison(Me);
        await vRig.Comparisons.InsertAsync(vRow, new[] { Slot(vRow.ComparisonId, "A", vAsset.AssetId) });

        await vRig.Service.DeleteAssetAsync(vAsset.AssetId, Me);

        var vSlot = (await vRig.Comparisons.SlotsAsync(vRow.ComparisonId)).Single();
        Assert.Null(vSlot.AssetId);
        Assert.Equal("Failed", vSlot.State);
    }

    /// <summary>REQ-UI-157: the library size is the sum of every file, counting no other user's library under the first owner's folder.</summary>
    [Fact(DisplayName = "REQ-UI-157 LibrarySizeSumsFilesAndSkipsOtherLibraries")]
    public void REQ_UI_157_LibrarySizeSumsFilesAndSkipsOtherLibraries()
    {
        var vFolder = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(vFolder, "assets", "a"));
        Directory.CreateDirectory(Path.Combine(vFolder, "users", "other"));
        File.WriteAllBytes(Path.Combine(vFolder, "TrStudio.db"), new byte[1000]);
        File.WriteAllBytes(Path.Combine(vFolder, "assets", "a", "x.png"), new byte[500]);
        File.WriteAllBytes(Path.Combine(vFolder, "users", "other", "y.png"), new byte[7000]);

        Assert.Equal(1500, LibrarySize.MeasureBytes(vFolder, aSkipOtherLibraries: true));
        Assert.Equal(8500, LibrarySize.MeasureBytes(vFolder, aSkipOtherLibraries: false));
        Assert.Equal(0, LibrarySize.MeasureBytes(Path.Combine(vFolder, "missing"), true));
    }

    /// <summary>REQ-UI-157: the Account line reads in whole MB, and says less than 1 MB for a small library.</summary>
    [Fact(DisplayName = "REQ-UI-157 LibraryUseLabelReadsInMegabytes")]
    public void REQ_UI_157_LibraryUseLabelReadsInMegabytes()
    {
        Assert.Equal("Your library uses 3 MB on this Mac", TrStudioUI.Navigation.StudioPresets.LibraryUseLabel(3L * 1048576));
        Assert.Equal("Your library uses less than 1 MB on this Mac", TrStudioUI.Navigation.StudioPresets.LibraryUseLabel(1000));
        Assert.Equal("Your library uses 0 MB on this Mac", TrStudioUI.Navigation.StudioPresets.LibraryUseLabel(0));
    }
}
