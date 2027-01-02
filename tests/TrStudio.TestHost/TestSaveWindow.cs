using TrStudioUI.Services;

/// <summary>
/// TEST ONLY: answers in place of the Mac's save window, so the Films page can be checked in a browser. Without an answer set it is the browser's own stand-in,
/// which says that it cannot. The copying is the app's own.
/// </summary>
internal sealed class TestSaveWindow(Func<string> aLibrary) : IFileSaver, ISaveWindow
{
    private string objAnswer = "none";
    private string objFolder = string.Empty;

    public static void Map(WebApplication aApp) => aApp.MapPost("/test/film-save", (string answer, string? folder, TestSaveWindow aWindow) =>
    {
        aWindow.objAnswer = answer;
        aWindow.objFolder = folder ?? string.Empty;
        return Results.Ok();
    });

    public Task<FileSaveResult> SaveAsync(string aPath, string aTitle, CancellationToken aCancellationToken = default) =>
        (objAnswer == "none" ? (IFileSaver)new NoFileSaver() : new WindowFileSaver(this, () => [aLibrary()])).SaveAsync(aPath, aTitle, aCancellationToken);

    public Task<ISavePlace?> AskAsync(string aName) => Task.FromResult<ISavePlace?>(objAnswer switch
    {
        "closed" => null,
        "library" => new FolderSavePlace(Path.Combine(aLibrary(), aName)),
        _ => new FolderSavePlace(Path.Combine(objFolder, aName)),
    });
}
