using System.Text;
using TechieRag.Abstractions;
using TechieRag.Models;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>Turns plain text into a story with scenes through the text model chosen in the app's settings (BRD-336).</summary>
public static class CartoonWriter
{
    /// <summary>What the model is told.</summary>
    /// <param name="aNames">The names in the Character library.</param>
    /// <returns>The instruction.</returns>
    public static string Instruction(IReadOnlyList<string> aNames) => new StringBuilder()
        .AppendLine("You turn a story into the scenes of a short cartoon. Answer with one JSON object and nothing else:")
        .AppendLine("""{"title":"...","language":"Hindi or English or the story's language","end_text":"one short closing line in the story's language","scenes":[{"people":["Name"],"place":"...","staging":"...","props":"...","action":"...","lines":[["Name","the spoken words"]]}]}""")
        .AppendLine("Rules:")
        .AppendLine("- Keep the story's order, events and people. Add no person, and leave nobody out.")
        .AppendLine("- Words the story puts in someone's mouth are kept word for word, in the story's own language and letters.")
        .AppendLine("- One scene is one moment in one place without a cut. At most two people speak in a scene, each once, one or two short sentences each.")
        .AppendLine("- people: everyone seen in the scene, by name. Someone who walks in during the scene is in it.")
        .AppendLine("- place: in English, the same words every time the story is in the same place.")
        .AppendLine("- staging: in English, who stands where and what each hand holds or does.")
        .AppendLine("- action: in English, what happens, in order.")
        .AppendLine("- lines: an empty list when nobody speaks.")
        .Append("- The characters kept are: ").Append(string.Join(", ", aNames)).Append(". Use exactly these spellings for them; write any other person with the name the story has.")
        .ToString();

    /// <summary>Asks the model; an answer that cannot be read is asked for once more with the reason.</summary>
    /// <param name="aModel">The chosen model.</param>
    /// <param name="aText">The plain story.</param>
    /// <param name="aNames">The names in the Character library.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The story, or the problem in plain words.</returns>
    public static async Task<(CartoonStory? Story, string Problem)> WriteAsync(ILlmProvider aModel, string aText, IReadOnlyList<string> aNames, CancellationToken aCancellationToken)
    {
        var vMessages = new List<ChatMessage> { ChatMessage.System(Instruction(aNames)), ChatMessage.User(aText) };
        var vProblem = string.Empty;
        for (var vTry = 0; vTry < 2; vTry++)
        {
            string vAnswer;
            try
            {
                var vResponse = await aModel.ChatAsync(vMessages, new LlmCompletionOptions { Temperature = 0.2f, MaxTokens = 16000 }, aCancellationToken).ConfigureAwait(false);
                vAnswer = vResponse.Content ?? string.Empty;
            }
            catch (Exception vException) when (!aCancellationToken.IsCancellationRequested)
            {
                return (null, "The chosen text model did not answer: " + vException.Message);
            }

            var vStart = vAnswer.IndexOf('{', StringComparison.Ordinal);
            var vEnd = vAnswer.LastIndexOf('}');
            var vRead = vStart >= 0 && vEnd > vStart
                ? CartoonStoryReader.Read(vAnswer[vStart..(vEnd + 1)], "the text model's answer")
                : new CartoonReadResult(null, false, "The answer has no JSON object.");
            if (vRead.Story is { } vStory)
            {
                return (vStory, string.Empty);
            }

            vProblem = vRead.Problem ?? string.Empty;
            vMessages.Add(ChatMessage.Assistant(vAnswer));
            vMessages.Add(ChatMessage.User("That could not be used: " + vProblem + " Answer again with the one JSON object only."));
        }

        return (null, "The chosen text model could not turn the story into scenes. " + vProblem);
    }
}
