using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// The pictures of a request as TechieRag's engines read them: PNG, JPEG or BMP. A WebP picture is written as PNG beside the result, with the same dots, and taken
/// away afterwards; the user's own file is only read. Anything else is refused before the work starts (REQ-FN-191).
/// </summary>
internal sealed class EnginePictures : IDisposable
{
    private readonly List<string> objMade = [];

    private EnginePictures(LocalStudioWork aWork) => Work = aWork;

    /// <summary>The work, with every picture in a form the engine reads.</summary>
    public LocalStudioWork Work { get; private set; }

    /// <summary>What is wrong with a picture; null when all can be read.</summary>
    /// <param name="aWork">The work.</param>
    /// <returns>The reason, in one plain line.</returns>
    public static StudioError? Problem(LocalStudioWork aWork) =>
        aWork.Inputs.Any(aInput => IsPicture(aInput.Role) && File.Exists(aInput.Path) && KindOf(aInput.Path) == Kind.Other)
            ? new StudioError(StudioErrorCode.InputNotSupported, "One of the pictures is not a PNG, JPEG or WebP file, whatever its name says. Save it as PNG or JPEG first; nothing was started.") : null;

    /// <summary>Makes the pictures ready.</summary>
    /// <param name="aWork">The work.</param>
    /// <param name="aCancellationToken">Stops it.</param>
    /// <returns>Dispose it when the engine is done.</returns>
    public static async Task<EnginePictures> PrepareAsync(LocalStudioWork aWork, CancellationToken aCancellationToken)
    {
        var vReady = new EnginePictures(aWork);
        try
        {
            var vInputs = aWork.Inputs.ToArray();
            for (var vIndex = 0; vIndex < vInputs.Length; vIndex++)
            {
                if (!IsPicture(vInputs[vIndex].Role) || !File.Exists(vInputs[vIndex].Path) || KindOf(vInputs[vIndex].Path) != Kind.Web)
                {
                    continue;
                }

                var vPng = $"{aWork.OutputBase}-given-{vIndex}.png";
                vReady.objMade.Add(vPng);
                using var vPicture = await SixLabors.ImageSharp.Image.LoadAsync(vInputs[vIndex].Path, aCancellationToken).ConfigureAwait(false);
                vPicture.Mutate(static aPicture => aPicture.AutoOrient());
                await vPicture.SaveAsPngAsync(vPng, aCancellationToken).ConfigureAwait(false);
                vInputs[vIndex] = vInputs[vIndex] with { Path = vPng };
            }

            vReady.Work = aWork with { Inputs = vInputs };
            return vReady;
        }
        catch (Exception vFailed)
        {
            vReady.Dispose();
            if (vFailed is ImageFormatException)
            {
                throw new StudioContractException(new StudioError(StudioErrorCode.InputNotSupported, "One of the WebP pictures cannot be read. Save it as PNG or JPEG first.", false, vFailed.Message), vFailed);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var vFile in objMade)
        {
            File.Delete(vFile);
        }
    }

    private enum Kind
    {
        Ready,
        Web,
        Other,
    }

    private static bool IsPicture(StudioReferenceRole aRole) =>
        aRole is not (StudioReferenceRole.VoiceSample or StudioReferenceRole.Soundtrack or StudioReferenceRole.SourceClip or StudioReferenceRole.MotionClip);

    /// <summary>What the first bytes say; a name can be wrong.</summary>
    private static Kind KindOf(string aPath)
    {
        Span<byte> vFirst = stackalloc byte[12];
        using var vFile = File.OpenRead(aPath);
        vFirst = vFirst[..vFile.ReadAtLeast(vFirst, 12, false)];
        return vFirst.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || vFirst.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || vFirst.StartsWith("BM"u8) ? Kind.Ready
            : vFirst.Length == 12 && vFirst.StartsWith("RIFF"u8) && vFirst[8..].SequenceEqual("WEBP"u8) ? Kind.Web : Kind.Other;
    }
}
