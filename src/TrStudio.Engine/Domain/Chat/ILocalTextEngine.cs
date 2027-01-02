using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>What a model says about itself.</summary>
/// <param name="ContextTokens">How many tokens it reads at once.</param>
/// <param name="TakesPictures">Whether it reads pictures.</param>
public sealed record LocalTextFacts(int? ContextTokens, bool TakesPictures);

/// <summary>
/// The text engine inside the app: TechieRag.Local. A seam, because the package reference is the integration window's
/// (<c>TechieRagLocalText</c> is compiled when TECHIERAG_LOCAL is defined). Without an engine, models in this app say NotAvailable.
/// </summary>
public interface ILocalTextEngine
{
    /// <summary>Reads a model's own description without loading it.</summary>
    LocalTextFacts Read(LocalTextFiles aFiles);

    /// <summary>Loads exactly this model, or keeps it when it is loaded. Nothing is downloaded.</summary>
    /// <param name="aVersionId">The version the files belong to.</param>
    /// <param name="aFiles">The files.</param>
    /// <param name="aCancellationToken">Stops the loading.</param>
    /// <exception cref="StudioContractException">It could not be loaded.</exception>
    Task LoadAsync(string aVersionId, LocalTextFiles aFiles, CancellationToken aCancellationToken);

    /// <summary>The version that is loaded, or null.</summary>
    string? LoadedVersionId { get; }

    /// <summary>Writes one answer with the loaded model.</summary>
    IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, CancellationToken aCancellationToken);

    /// <summary>Lets the model go and frees its memory.</summary>
    Task LetGoAsync(CancellationToken aCancellationToken);
}
