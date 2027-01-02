using Microsoft.AspNetCore.Components.Forms;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>Reads a file the user picked.</summary>
internal static class ChatFiles
{
    public static async Task<byte[]> ReadAsync(IBrowserFile aFile, long aLargest)
    {
        if (aFile.Size > aLargest)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, $"{aFile.Name} is larger than {aLargest / 1024 / 1024} MB."));
        }

        await using var vIn = aFile.OpenReadStream(aLargest);
        using var vAll = new MemoryStream();
        await vIn.CopyToAsync(vAll);
        return vAll.ToArray();
    }
}
