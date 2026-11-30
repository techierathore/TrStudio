namespace TrStudio.Engine.Domain.Episodes;

/// <summary>One file the creator picked, as text.</summary>
public sealed class EpisodeFileText
{
    /// <summary>The file's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The file's text.</summary>
    public string Text { get; set; } = string.Empty;
}

/// <summary>What the Episodes screen sends to read files, ask the price, or make the episode (BRD-259 to BRD-268).</summary>
public sealed class EpisodeRequest
{
    /// <summary>The picked files: one Lekhak file, or the files of a folder of parts.</summary>
    public List<EpisodeFileText> Files { get; set; } = new();

    /// <summary>The video model, or <see cref="EpisodeService.LocalModelId"/> for the ComfyUI on this Mac.</summary>
    public string? VideoModelId { get; set; }

    /// <summary>The picture model for the characters' reference pictures, or null for the one used last.</summary>
    public string? PictureModelId { get; set; }

    /// <summary>The look: a style preset's id, or null for none.</summary>
    public Guid? StylePresetId { get; set; }

    /// <summary>horizontal (the default) or vertical.</summary>
    public string? Orientation { get; set; }

    /// <summary>Whether spoken lines are drawn as captions (off by default).</summary>
    public bool Captions { get; set; }

    /// <summary>480p, 720p (the default) or 1080p (BRD-276).</summary>
    public string? Resolution { get; set; }
}

/// <summary>A part as read, for the screen.</summary>
/// <param name="PartNumber">The part's number.</param>
/// <param name="Shots">How many shots.</param>
/// <param name="Seconds">The shots' seconds added up.</param>
/// <param name="Calls">How many calls to the video model.</param>
/// <param name="ModelSeconds">The seconds asked of the model (what is paid for).</param>
/// <param name="Hook">The hook.</param>
/// <param name="Speaking">How many shots have a spoken line.</param>
public sealed record EpisodePartView(int PartNumber, int Shots, int Seconds, int Calls, int ModelSeconds, string Hook, int Speaking);

/// <summary>What reading the picked files gave.</summary>
public sealed class EpisodeReadView
{
    /// <summary>The series title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The characters' names.</summary>
    public List<string> Characters { get; set; } = new();

    /// <summary>The parts.</summary>
    public List<EpisodePartView> Parts { get; set; } = new();

    /// <summary>Every fault, in plain words; empty when the files can be made.</summary>
    public List<string> Faults { get; set; } = new();
}

/// <summary>The price before anything is sent.</summary>
public sealed class EpisodeQuoteView
{
    /// <summary>The whole price, US dollars: characters' pictures still to make plus every call still to make.</summary>
    public decimal TotalUsd { get; set; }

    /// <summary>Pictures of characters still to make.</summary>
    public int NewCharacters { get; set; }

    /// <summary>Calls still to make (finished ones of a stopped run are not counted).</summary>
    public int CallsToMake { get; set; }

    /// <summary>Calls already finished and kept.</summary>
    public int CallsKept { get; set; }

    /// <summary>A plain note, e.g. "carries on from shot 7".</summary>
    public string? Note { get; set; }

    /// <summary>The resolution the price is for.</summary>
    public string Resolution { get; set; } = EpisodeService.DefaultResolution;

    /// <summary>The whole price at each resolution, lowest first (BRD-276); empty for a model with one price.</summary>
    public List<EpisodeResolutionPrice> Resolutions { get; set; } = new();

    /// <summary>The provider's balance now (BRD-274).</summary>
    public TrStudio.Models.Contracts.ProviderBalanceResponse? Balance { get; set; }

    /// <summary>How much the balance is short of the whole price, or null when it covers it or is not given (BRD-275).</summary>
    public decimal? MissingUsd { get; set; }
}

/// <summary>The whole price at one resolution.</summary>
/// <param name="Resolution">480p, 720p or 1080p.</param>
/// <param name="TotalUsd">The whole price.</param>
public sealed record EpisodeResolutionPrice(string Resolution, decimal TotalUsd);

/// <summary>A model offered on the Episodes screen.</summary>
/// <param name="Id">The model id.</param>
/// <param name="Name">The name shown.</param>
/// <param name="KeepsCharacters">Whether it takes the characters' reference pictures.</param>
public sealed record EpisodeModelOption(string Id, string Name, bool KeepsCharacters);

/// <summary>A look offered on the Episodes screen.</summary>
/// <param name="Id">The style preset's id.</param>
/// <param name="Name">Its name.</param>
public sealed record EpisodeStyleOption(Guid Id, string Name);

/// <summary>What the Episodes screen offers.</summary>
public sealed class EpisodeOptionsView
{
    /// <summary>The connected video models, the one that keeps characters first.</summary>
    public List<EpisodeModelOption> VideoModels { get; set; } = new();

    /// <summary>The connected picture models, the one used last first.</summary>
    public List<EpisodeModelOption> PictureModels { get; set; } = new();

    /// <summary>The style presets.</summary>
    public List<EpisodeStyleOption> Styles { get; set; } = new();

    /// <summary>Whether a ComfyUI answers on this Mac.</summary>
    public bool LocalAvailable { get; set; }

    /// <summary>What Local means right now, in plain words.</summary>
    public string LocalNote { get; set; } = string.Empty;

    /// <summary>Where finished episodes are written.</summary>
    public string OutputFolder { get; set; } = string.Empty;
}
