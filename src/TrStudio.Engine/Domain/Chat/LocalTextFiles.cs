namespace TrStudio.Engine.Domain.Chat;

/// <summary>Where one version's files are on this Mac, as the engine opens them.</summary>
/// <param name="Place">The folder of an ONNX model, or the one GGUF file. It may be on any disk.</param>
/// <param name="GgufSha256">The digest the GGUF file must have; null for an ONNX folder.</param>
public sealed record LocalTextFiles(string Place, string? GgufSha256 = null);
