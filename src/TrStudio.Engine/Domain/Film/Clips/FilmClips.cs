using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Comfy;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>
/// Makes the shots of Films and Episodes, one at a time, in the ComfyUI of this computer: the same one that draws the film's
/// sheets, whatever computer is chosen on Hardware and Setup. See <see cref="ClipGraph"/> for how.
/// </summary>
public class FilmClips(IConfiguration aSettings)
{
    private static readonly FilmHttp objHttp = new();

    internal ComfyApiClient Comfy() => new(objHttp, new ComfyUiOptions { BaseUrl = FilmHttp.Local(aSettings["Film:Comfy"]) });

    /// <summary>Where the shots go at this moment: the server of the call, else this computer's own ComfyUI.</summary>
    internal string Address => new ComfyUiOptions { BaseUrl = aSettings["Film:Comfy"] ?? string.Empty }.BaseUrl;

    /// <summary>The longest one shot may take before it counts as stuck.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromMinutes(30);

    /// <summary>How often a broken movement is made again; after that the best one is kept.</summary>
    internal const int Again = 2;

    /// <summary>How often ComfyUI is asked whether the shot is ready.</summary>
    public TimeSpan Look { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Where the talking node comes from, for the person who has to add it.</summary>
    public const string TalkingNodeAddress = "https://github.com/voidash/ComfyUI-talkinghead";

    /// <summary>One plain line about what ComfyUI is missing, or null when every shot can be made.</summary>
    public virtual Task<string?> ReadyProblemAsync(CancellationToken aStop = default) => ReadyProblemAsync(true, aStop);

    /// <summary>The same; with <paramref name="aMoving"/> false only the files of the first picture are asked for (the shot is made elsewhere).</summary>
    public virtual async Task<string?> ReadyProblemAsync(bool aMoving, CancellationToken aStop)
    {
        JsonObject? vNodes;
        using var vScope = ComfyServerScope.Enter(null);
        try
        {
            vNodes = JsonNode.Parse(await Comfy().GetObjectInfoAsync(aStop).ConfigureAwait(false)) as JsonObject;
        }
        catch (Exception vProblem) when (vProblem is ComfyApiException or InvalidDataException)
        {
            return "ComfyUI is not running. Open ComfyUI, wait until its page shows, then press the button again.";
        }

        return Missing(vNodes, aMoving);
    }

    internal static string? Missing(JsonObject? aNodes, bool aMoving = true)
    {
        bool Has(string aNode, string aInput, string aFile)
        {
            var vList = aNodes?[aNode]?["input"]?["required"]?[aInput]?.AsArray();
            // ComfyUI lists the files either as the first item or, in its newer form, under "options".
            var vFiles = vList?[0] as JsonArray ?? (vList?.Count > 1 ? vList[1]?["options"] as JsonArray : null);
            return vFiles?.Any(aItem => aItem?.ToString() == aFile) == true;
        }

        var vFiles = new (string Node, string Input, string File)[]
        {
            ("UNETLoader", "unet_name", FilmPictures.Klein), ("CLIPLoader", "clip_name", FilmPictures.Encoder), ("VAELoader", "vae_name", FilmPictures.Vae),
            ("CheckpointLoaderSimple", "ckpt_name", ClipGraph.Mover), ("CLIPLoader", "clip_name", ClipGraph.MoverText)
        }.Take(aMoving ? 5 : 3).Where(aNeed => !Has(aNeed.Node, aNeed.Input, aNeed.File)).Select(aNeed => aNeed.File).ToList();
        if (vFiles.Count > 0)
        {
            return $"ComfyUI does not have {string.Join(" and ", vFiles)}. Add it in the Model Library, then press the button again.";
        }

        return !aMoving || aNodes?.ContainsKey(ClipGraph.SpeakNode) == true && aNodes.ContainsKey(ClipGraph.AvatarNode) ? null
            : $"ComfyUI does not have the talking node. In ComfyUI open Manager, choose Install via Git URL, paste {TalkingNodeAddress} and restart ComfyUI.";
    }

    private static double Seconds(byte[] aWav)
    {
        var (vSamples, vRate) = CartoonSound.ReadMono(aWav);
        return vSamples.Length / (double)vRate;
    }

    /// <summary>Makes one shot and puts the MP4 at the path asked.</summary>
    /// <exception cref="ClipException">ComfyUI refused it, failed or took too long.</exception>
    public virtual async Task<ClipResult> MakeAsync(ClipRequest aRequest, CancellationToken aStop)
    {
        using var vScope = ComfyServerScope.Enter(null);
        var vComfy = Comfy();
        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aStop);
        var vStop = vLimit.Token;
        await ComfyRunGate.Shared.WaitAsync(aStop).ConfigureAwait(false);
        try
        {
            vLimit.CancelAfter(Longest);
            var vWatch = Stopwatch.StartNew();
            var vId = Guid.NewGuid().ToString("N");
            var vSend = Sender(vComfy, vId, vStop);
            var vSeenPictures = await PicturesAsync(aRequest, vSend).ConfigureAwait(false);

            var vLines = aRequest.Turns.Count > 0 ? aRequest.Turns
                : aRequest.ReferenceAudio.Select((aSound, aIndex) => new ClipTurn(string.Empty, aRequest.ReferenceImages.ElementAtOrDefault(aIndex), aSound)).ToList();
            var vTurns = new List<(string?, string, double)>();
            foreach (var vLine in vLines)
            {
                var vSeconds = Seconds(await File.ReadAllBytesAsync(vLine.Sound, vStop).ConfigureAwait(false));
                vTurns.Add((vLine.Picture is null ? null : await vSend(vLine.Picture).ConfigureAwait(false), await vSend(vLine.Sound).ConfigureAwait(false), vSeconds));
            }

            var vInputs = vSeenPictures with { Turns = vTurns };
            var vJob = await vComfy.PostPromptAsync(ClipGraph.Write(aRequest, vInputs), vId, vStop).ConfigureAwait(false);
            decimal? vPeak = null;
            (double Score, ComfyOutputFile Clip)? vBest = null;
            var vAgain = 0;
            for (var vRound = 0; ; vRound++)
            {
                await Task.Delay(Look, vStop).ConfigureAwait(false);
                if (vRound % 5 == 0 && await vComfy.GetMemoryAsync(vStop).ConfigureAwait(false) is { } vMemory)
                {
                    vPeak = Math.Max(vPeak ?? 0, vMemory.RamUsedGb);
                }

                if (await vComfy.GetHistoryAsync(vJob, vStop).ConfigureAwait(false) is not { } vEnd)
                {
                    continue;
                }

                var vClip = vEnd.Files.FirstOrDefault(aFile => aFile.FileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase));
                if (!vEnd.Success || vClip is null)
                {
                    throw new ClipException(vEnd.Error ?? "ComfyUI gave no clip.");
                }

                var vSmall = vEnd.Files.Where(aFile => aFile.Type == "temp" && aFile.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToList();
                if (vTurns.Count == 0 && vSmall.Count > 1)
                {
                    var vSeen = new List<byte[]>();
                    foreach (var vFile in vSmall)
                    {
                        vSeen.Add(await vComfy.DownloadAsync(vFile, vStop).ConfigureAwait(false));
                    }

                    var vScore = ClipWatch.Score(vSeen, ClipGraph.Parts(aRequest, ClipPlan.Seconds(aRequest.Frames), ClipPlan.FramesPerSecond));
                    if (vBest is null || vScore < vBest.Value.Score)
                    {
                        vBest = (vScore, vClip);
                    }

                    if (vScore > ClipWatch.Limit && vAgain < Again)
                    {
                        vJob = await vComfy.PostPromptAsync(ClipGraph.Write(aRequest, vInputs, ++vAgain), vId, vStop).ConfigureAwait(false);
                        continue;
                    }

                    vClip = vBest.Value.Clip;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(aRequest.OutputPath)!);
                await File.WriteAllBytesAsync(aRequest.OutputPath, await vComfy.DownloadAsync(vClip, vStop).ConfigureAwait(false), vStop).ConfigureAwait(false);
                return new ClipResult(aRequest.OutputPath, vWatch.Elapsed, vPeak);
            }
        }
        catch (ComfyApiException vProblem)
        {
            throw new ClipException(vProblem.Message);
        }
        catch (OperationCanceledException) when (!aStop.IsCancellationRequested)
        {
            throw new ClipException($"ComfyUI did not finish the shot in {Longest.TotalMinutes:0} minutes");
        }
        finally
        {
            ComfyRunGate.Shared.Release();
        }
    }

    /// <summary>Uploads each file of one job once and gives its name in ComfyUI.</summary>
    private static Func<string, Task<string>> Sender(ComfyApiClient aComfy, string aId, CancellationToken aStop)
    {
        var vNames = new Dictionary<string, string>(StringComparer.Ordinal);
        return async aPath =>
        {
            if (!vNames.TryGetValue(aPath, out var vName))
            {
                var vFile = $"trstudio-{aId}-{vNames.Count}{Path.GetExtension(aPath)}";
                vName = vNames[aPath] = await aComfy.UploadImageAsync(await File.ReadAllBytesAsync(aPath, aStop).ConfigureAwait(false), vFile, aStop).ConfigureAwait(false);
            }

            return vName;
        };
    }

    /// <summary>The shot's reference pictures and its place, uploaded; no spoken lines.</summary>
    private static async Task<ClipInputs> PicturesAsync(ClipRequest aRequest, Func<string, Task<string>> aSend)
    {
        var vPictures = new List<string>();
        foreach (var vPicture in aRequest.ReferenceImages)
        {
            vPictures.Add(await aSend(vPicture).ConfigureAwait(false));
        }

        return new ClipInputs(vPictures, aRequest.Place is null ? null : await aSend(aRequest.Place).ConfigureAwait(false), []);
    }

    /// <summary>Draws only the shot's first picture with the picture model on this computer and gives the PNG (BRD-356).</summary>
    /// <exception cref="ClipException">ComfyUI refused it, failed or took too long.</exception>
    public virtual async Task<byte[]> FirstPictureAsync(ClipRequest aRequest, CancellationToken aStop)
    {
        using var vScope = ComfyServerScope.Enter(null);
        var vComfy = Comfy();
        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aStop);
        var vStop = vLimit.Token;
        await ComfyRunGate.Shared.WaitAsync(aStop).ConfigureAwait(false);
        try
        {
            vLimit.CancelAfter(Longest);
            var vId = Guid.NewGuid().ToString("N");
            var vInputs = await PicturesAsync(aRequest, Sender(vComfy, vId, vStop)).ConfigureAwait(false);
            var vJob = await vComfy.PostPromptAsync(ClipGraph.Write(aRequest, vInputs, aOpeningOnly: true), vId, vStop).ConfigureAwait(false);
            while (true)
            {
                await Task.Delay(Look, vStop).ConfigureAwait(false);
                if (await vComfy.GetHistoryAsync(vJob, vStop).ConfigureAwait(false) is not { } vEnd)
                {
                    continue;
                }

                var vPicture = vEnd.Files.FirstOrDefault(aFile => aFile.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
                return !vEnd.Success || vPicture is null
                    ? throw new ClipException(vEnd.Error ?? "ComfyUI gave no first picture.")
                    : await vComfy.DownloadAsync(vPicture, vStop).ConfigureAwait(false);
            }
        }
        catch (ComfyApiException vProblem)
        {
            throw new ClipException(vProblem.Message);
        }
        catch (OperationCanceledException) when (!aStop.IsCancellationRequested)
        {
            throw new ClipException($"ComfyUI did not draw the first picture in {Longest.TotalMinutes:0} minutes");
        }
        finally
        {
            ComfyRunGate.Shared.Release();
        }
    }
}
