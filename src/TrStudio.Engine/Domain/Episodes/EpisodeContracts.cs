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
    /// <summary>Selected film look for the local pipeline.</summary>
    public bool? Cartoon { get; set; }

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

    /// <summary>480p, 720p (the default) or 1080p (BRD-276); not used on Local, which asks for 1280 by 704.</summary>
    public string? Resolution { get; set; }

    /// <summary>On Local: <c>local</c> makes each spoken line into speech with the local voice, <c>none</c> makes none; null is none.</summary>
    public string? Voice { get; set; }

    /// <summary>"h3" to make the talking shots of a Local episode as film shots (BRD-287); otherwise the ComfyUI video model.</summary>
    public string? Talking { get; set; }

    /// <summary>The size of the film shots: 768x1344, 480x864 or 640x640 (BRD-288).</summary>
    public string? TalkingSize { get; set; }

    /// <summary>The one shot made at 768 x 1344 to compare, or null (BRD-288).</summary>
    public int? BigShot { get; set; }

    /// <summary>The ComfyUI server a Local episode is made on (REQ-FN-165); with a TrStudio helper, the talking shots, the voice and the speech check run there too (REQ-FN-167). Null: the default.</summary>
    public Guid? ComfyServerId { get; set; }

    /// <summary>The language of the spoken lines: one the script carries lines in; null or the script's own language for the script's lines (REQ-FN-163).</summary>
    public string? Language { get; set; }

    /// <summary>Whether a tune made on Local (ACE-Step in ComfyUI) plays under the whole episode (REQ-UI-188); ignored for a paid model.</summary>
    public bool Music { get; set; }
}

/// <summary>One ComfyUI server in the Episodes pick (REQ-FN-165).</summary>
/// <param name="Id">The server's id.</param>
/// <param name="Name">The name.</param>
/// <param name="IsDefault">True for the default.</param>
/// <param name="HasHelper">True when it has a TrStudio helper.</param>
public sealed record EpisodeServerOption(Guid Id, string Name, bool IsDefault, bool HasHelper);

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

    /// <summary>The languages the script's lines are written in, its own first (REQ-FN-163).</summary>
    public List<string> Languages { get; set; } = new();

    /// <summary>The shots that do not say where the things and hands are, e.g. "Part 1, shot 4"; listed before Make episode (REQ-UI-187).</summary>
    public List<string> NoStaging { get; set; } = new();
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

    /// <summary>Film shots: the minutes the shots still to make will take, from the measured rate (BRD-290); null otherwise.</summary>
    public decimal? EstimateMinutes { get; set; }

    /// <summary>Film shots: the estimate in plain words, e.g. "About 2 h 37 min: …"; null otherwise.</summary>
    public string? EstimateText { get; set; }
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

    /// <summary>The ComfyUI models that make a character's picture (the purpose "character picture"), the one used last first.</summary>
    public List<EpisodeModelOption> LocalPictureModels { get; set; } = new();

    /// <summary>The ComfyUI model that makes each shot's picture from the character's picture (keeps the face), or null when none is saved.</summary>
    public string? LocalKeepFaceName { get; set; }

    /// <summary>The ComfyUI model that makes the clips, or null when none is saved.</summary>
    public string? LocalVideoName { get; set; }

    /// <summary>One line naming the video models the picked server brings (REQ-UI-193).</summary>
    public string ServerVideoModels { get; set; } = string.Empty;

    /// <summary>The size Local asks of the clips and the size of the finished file, in words.</summary>
    public string LocalSizeNote { get; set; } = "1280 x 704, finished at 1920 x 1080";

    /// <summary>Whether the local voice server answers and is ready.</summary>
    public bool LocalVoiceReady { get; set; }

    /// <summary>What the local voice is right now, in plain words (says how to start it when it does not answer).</summary>
    public string LocalVoiceNote { get; set; } = string.Empty;

    /// <summary>The ComfyUI servers to pick from, the default first (REQ-FN-165).</summary>
    public List<EpisodeServerOption> Servers { get; set; } = new();

    /// <summary>The server these options were read for (the pick, else the default), or null when none is saved.</summary>
    public Guid? ServerId { get; set; }

    /// <summary>The name Local carries on screen: "Local (ComfyUI on &lt;name&gt;)" (REQ-FN-165).</summary>
    public string LocalLabel { get; set; } = "Local (ComfyUI)";

    /// <summary>A plain line on where the talking shots, voice and speech check run for that server (REQ-FN-167).</summary>
    public string ServerNote { get; set; } = string.Empty;

    /// <summary>Whether ComfyUI has the ACE-Step model that makes the music (REQ-UI-188).</summary>
    public bool MusicReady { get; set; }

    /// <summary>What the music model is right now, in plain words.</summary>
    public string MusicNote { get; set; } = string.Empty;

    /// <summary>Where finished episodes are written.</summary>
    public string OutputFolder { get; set; } = string.Empty;

    /// <summary>Whether a ComfyUI video model is saved for Local (the other way to make talking shots).</summary>
    public bool LocalVideoAvailable { get; set; }

    /// <summary>Whether ComfyUI has what film shots need.</summary>
    public bool ClipsReady { get; set; }

    /// <summary>Whether TechieRag can make the talking shots here: its model is on this Mac and ComfyUI has the first picture's files (F1).</summary>
    public bool TechieRagReady { get; set; }

    /// <summary>Whether this build has engines of its own, which make every part of an episode without another program (REQ-FN-195).</summary>
    public bool ThisMacReady { get; set; }

    /// <summary>Whether ComfyUI, TechieRag and the voice server were looked for too; false when only this Mac's own engines were asked about.</summary>
    public bool OthersAsked { get; set; } = true;

    /// <summary>What film shots are right now, in plain words.</summary>
    public string ClipsNote { get; set; } = string.Empty;

    /// <summary>The talking video program chosen on Hardware and Setup (REQ-UI-191); Episodes plans shots from its limits.</summary>
    public string TalkingProgramName { get; set; } = string.Empty;

    /// <summary>The chosen program's limits in one plain line (seconds, frames, sizes, how many pictures and voices).</summary>
    public string TalkingLimits { get; set; } = string.Empty;

    /// <summary>The sizes film shots are offered at (BRD-288), the default first-chosen size marked.</summary>
    public List<EpisodeClipSizeOption> ClipSizes { get; set; } = new();
}

/// <summary>One size offered for talking film shots.</summary>
/// <param name="Key">The value sent, e.g. 480x864.</param>
/// <param name="Label">The size as shown, e.g. 480 × 864.</param>
/// <param name="Use">What it is for.</param>
/// <param name="Default">Whether it is chosen at first.</param>
public sealed record EpisodeClipSizeOption(string Key, string Label, string Use, bool Default);
