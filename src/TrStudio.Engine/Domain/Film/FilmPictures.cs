using Microsoft.Extensions.Configuration;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

internal sealed record FilmView(string Label, string Direction, int Width, int Height);

internal interface IFilmPictures
{
    Task<byte[]> MakeAsync(FilmSubject aSubject, FilmView aView, byte[]? aReference, CancellationToken aStop);

    /// <summary>Draws a view that follows several of a person's pictures, the most important one first. A way that can follow only one takes the first.</summary>
    Task<byte[]> FollowAsync(FilmSubject aSubject, FilmView aView, IReadOnlyList<byte[]> aFollowed, CancellationToken aStop) => MakeAsync(aSubject, aView, aFollowed.FirstOrDefault(), aStop);

    /// <summary>Lets the picture models go, so the text model has room.</summary>
    Task FreeAsync(CancellationToken aStop) => Task.CompletedTask;

    /// <summary>The exact version that draws a view, for the person who looks at the sheet.</summary>
    /// <param name="aFollows">Whether the view follows another picture.</param>
    string Maker(bool aFollows) => string.Empty;
}

/// <summary>Generate separate images, using the first generated panel as the image input for the remaining edits.</summary>
internal sealed class FilmPictures(FilmHttp aHttp, IConfiguration aSettings) : IFilmPictures
{
    internal const string Klein = "klein4b-distilled.safetensors";
    internal const string Encoder = "qwen_3_4b.safetensors";
    internal const string Vae = "flux2-vae.safetensors";

    public string Maker(bool aFollows) => $"{Klein} (ComfyUI)";

    internal static FilmView[] Views(FilmSubject aSubject)
    {
        if (aSubject.Name.StartsWith("character_", StringComparison.Ordinal))
            return [
                new("Face", "Zoom in tightly to a frontal head portrait. Include all hair, chin and shoulder tops. Neutral closed mouth, no smile.", 512, 640),
                new("Front", "One standing figure facing directly forward. Full body centred from hair to both shoe soles with margin. Relaxed arms, neutral face, no smile.", 448, 896),
                new("Back", "Rotate this same standing figure exactly 180 degrees. Full length rear view, back of head toward viewer. No face visible. Preserve outfit seams, build, hair and shoes.", 448, 896)
            ];
        if (aSubject.Name.StartsWith("prop_", StringComparison.Ordinal))
            return [
                new("Front", "Studio catalogue product photograph. A single inanimate object lying by itself on a seamless grey surface. Front view, centred with margin. Unworn, no human in frame.", 640, 512),
                new("Side", "Turn the same single object to show its side profile from a three-quarter angle. Preserve the exact shape, material and colour. No hands.", 640, 512),
                new("Scale", "Show this same single object resting across an open adult palm for scale. Include the complete object and hand. Keep real proportions.", 640, 512)
            ];
        var vDetails = aSubject.Details.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (vDetails.Length > 8)
            throw new InvalidDataException("Use at most eight close-ups for one place.");
        return [
            new("Wide", "Wide establishing shot from the front left corner at eye level. Show the complete set with the main working surface in the foreground.", 768, 512),
            new("Reverse", "Change the camera viewpoint to a high bird's-eye view from the opposite back right corner. Look steeply down across the set, showing the floor and tops of the furniture. Keep the objects, materials and lighting.", 768, 512),
            .. vDetails.Select(aDetail => new FilmView(aDetail, $"Extreme close-up of {aDetail}. Fill the frame with that detail in sharp focus. The same setting is softly blurred behind it.", 640, 448))
        ];
    }

    /// <summary>The words that ask for one view of a sheet, the same ones for every way of drawing it.</summary>
    internal static string Prompt(FilmSubject aSubject, FilmView aView, bool aFollows)
    {
        var vLocation = aSubject.Name.StartsWith("location_", StringComparison.Ordinal);
        var vBackground = vLocation
            ? "Unoccupied set. Only the listed objects. Keep all other surfaces clear."
            : "Seamless light grey studio backdrop, soft diffuse illumination. No furniture or scenery.";
        // Repeating the whole set description in a detail shot can make the model draw a second set behind it.
        var vSubject = vLocation && aFollows && aView.Label is not ("Wide" or "Reverse")
            ? "Crop into the reference. Retain the original light, materials and style."
            : $"Subject: {aSubject.Description}.";
        // "Fine lines" stood here once; it asks for wrinkles, and it was asked of everybody whatever their age.
        var vLook = aSubject.Cartoon ? FilmLook.Direction(true) :
            aSubject.Name.StartsWith("character_", StringComparison.Ordinal)
                ? $"Unretouched DSLR photograph of one real living human. Natural skin pores, individual hair strands and woven clothing. {FilmPlanner.Age("This person", aSubject.Description)}{(aFollows ? "Preserve the identical face, age, build, hairstyle and clothes of the reference person." : "")}"
                : vLocation ? $"True-to-life colour photograph of a real place with real materials and textures. {StoryLight.Sentence(StoryLight.Of(aSubject.Description))}"
                : "True-to-life colour photograph of real physical objects and textures.";
        var vPrompt = $"{vLook} {aView.Direction} {vSubject} {vBackground} Single image. No grid, labels, lettering or extra copies.";
        return FilmLook.Visual(vPrompt, aSubject.Cartoon);
    }

    internal static string Graph(FilmSubject aSubject, FilmView aView, string? aFile)
    {
        var (vGraph, _) = ServerModels.KleinGraph(Klein, [Encoder, Vae], aFile is not null);
        vGraph["74"]!["inputs"]!["text"] = Prompt(aSubject, aView, aFile is not null);
        vGraph["73"]!["inputs"]!["noise_seed"] = Random.Shared.NextInt64(1, int.MaxValue);
        vGraph["62"]!["inputs"]!["steps"] = 4;
        vGraph["63"]!["inputs"]!["cfg"] = 1.0;
        foreach (var vNode in new[] { "62", "66" })
        {
            vGraph[vNode]!["inputs"]!["width"] = aView.Width;
            vGraph[vNode]!["inputs"]!["height"] = aView.Height;
        }
        if (aFile is not null)
        {
            vGraph["76"]!["inputs"]!["image"] = aFile;
            vGraph["80"]!["inputs"]!["megapixels"] = 0.4;
        }
        // Preview returns a temporary PNG; the owner's named copy lives with the plan.
        vGraph["9"]!["class_type"] = "PreviewImage";
        vGraph["9"]!["inputs"]!.AsObject().Remove("filename_prefix");
        return vGraph.ToJsonString();
    }

    public async Task FreeAsync(CancellationToken aStop)
    {
        using var vScope = ComfyServerScope.Enter(null);
        var vApi = new ComfyApiClient(aHttp, new ComfyUiOptions { BaseUrl = FilmHttp.Local(aSettings["Film:Comfy"]) });
        try
        {
            if (!(await vApi.GetQueueAsync(aStop)).Busy)
                await vApi.FreeMemoryAsync(aStop);
        }
        catch (ComfyApiException)
        {
            // ComfyUI is not running, so it holds nothing.
        }
    }

    public async Task<byte[]> MakeAsync(FilmSubject aSubject, FilmView aView, byte[]? aReference, CancellationToken aStop)
    {
        using var vScope = ComfyServerScope.Enter(null);
        var vApi = new ComfyApiClient(aHttp, new ComfyUiOptions { BaseUrl = FilmHttp.Local(aSettings["Film:Comfy"]) });
        await ComfyRunGate.Shared.WaitAsync(aStop);
        try
        {
            // Someone else's job in ComfyUI is waited for; only one that never ends stops the film.
            for (var vUntil = DateTime.UtcNow.AddMinutes(30); (await vApi.GetQueueAsync(aStop)).Busy; await Task.Delay(2000, aStop))
            {
                if (DateTime.UtcNow > vUntil)
                    throw new InvalidDataException("ComfyUI has been busy with another job for 30 minutes. Continue when it finishes.");
            }

            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aStop);
            vLimit.CancelAfter(TimeSpan.FromMinutes(8));
            var vStop = vLimit.Token;
            var vId = Guid.NewGuid().ToString("N");
            var vFile = aReference is null ? null : await vApi.UploadImageAsync(aReference, $"film-{vId}.png", vStop);
            var vJob = await vApi.PostPromptAsync(Graph(aSubject, aView, vFile), vId, vStop);
            while (true)
            {
                await Task.Delay(500, vStop);
                var vResult = await vApi.GetHistoryAsync(vJob, vStop);
                if (vResult is null)
                    continue;
                var vImage = vResult.Files.FirstOrDefault(aFile => aFile.Section == "images");
                if (!vResult.Success || vImage is null)
                    throw new InvalidDataException(vResult.Error ?? "ComfyUI returned no picture.");
                return await vApi.DownloadAsync(vImage, vStop);
            }
        }
        finally
        {
            ComfyRunGate.Shared.Release();
        }
    }

    /// <summary>Preserve the whole panel, including feet and prop edges. Character composites are 3:2.</summary>
    internal static byte[] Join(string aName, byte[][] aViews)
    {
        var vPerson = aName.StartsWith("character_", StringComparison.Ordinal);
        var vRoom = aName.StartsWith("location_", StringComparison.Ordinal);
        var vRows = vRoom ? (aViews.Length + 1) / 2 : 1;
        var vHeight = vPerson ? 1024 : vRoom ? vRows * 480 : 448;
        using var vPage = new Image<Rgb24>(1536, vHeight, new Rgb24(245, 245, 245));
        for (var vIndex = 0; vIndex < aViews.Length; vIndex++)
        {
            var vWidth = vRoom ? (vIndex == aViews.Length - 1 && vIndex % 2 == 0 ? 1536 : 768) : 512;
            var vCellHeight = vHeight / vRows;
            using var vPanel = SixLabors.ImageSharp.Image.Load<Rgb24>(aViews[vIndex]);
            vPanel.Mutate(aImage => aImage.Resize(new ResizeOptions
                { Mode = ResizeMode.Max, Size = new Size(vWidth - 8, vCellHeight - 8) }));
            var vX = (vRoom ? vIndex % 2 : vIndex) * vWidth + (vWidth - vPanel.Width) / 2;
            var vY = (vRoom ? vIndex / 2 : 0) * vCellHeight + (vCellHeight - vPanel.Height) / 2;
            vPage.Mutate(aImage => aImage.DrawImage(vPanel, new Point(vX, vY), 1f));
        }
        using var vBytes = new MemoryStream();
        vPage.SaveAsPng(vBytes);
        return vBytes.ToArray();
    }
}
