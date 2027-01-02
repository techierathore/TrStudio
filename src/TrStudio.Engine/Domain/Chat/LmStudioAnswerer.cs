using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Film;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// LM Studio on this Mac, which the user started (BRD-381). Only a loopback address is ever asked, without proxy or redirect. It is never started
/// from here, no model is loaded or unloaded by hand, and an answer from another model than the chosen one is refused. LM Studio loads a big model
/// too, so each of its answers takes a turn in the one queue for heavy models.
/// </summary>
internal sealed class LmStudioAnswerer : IChatAnswerer, IDisposable
{
    /// <summary>The setting that holds another port. Without it LM Studio's own port is used.</summary>
    public const string AddressKey = "Chat:LmStudio";

    private const string OwnAddress = "http://localhost:1234";
    private const string Away = "LM Studio does not answer. Open LM Studio, start its local server, then press Retry.";
    private static readonly TimeSpan ListLimit = TimeSpan.FromSeconds(5);

    private readonly HttpClient objClient = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(3) })
    { Timeout = Timeout.InfiniteTimeSpan };

    private readonly string strAddress;
    private readonly IHeavyModelQueue? objQueue;

    public LmStudioAnswerer(IConfiguration aSettings, IHeavyModelQueue? aQueue = null) =>
        (strAddress, objQueue) = (aSettings[AddressKey] is { Length: > 0 } vSet ? vSet : OwnAddress, aQueue);

    public StudioChatProvider Provider => StudioChatProvider.LmStudio;

    public void Dispose() => objClient.Dispose();

    public async Task<IReadOnlyList<ChatModelFacts>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken)
    {
        try
        {
            return await ListAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (StudioContractException)
        {
            return [];
        }
    }

    public async Task<ChatModelFacts> FindAsync(StudioChatModelChoice aChoice, string aUserId, CancellationToken aCancellationToken)
    {
        var vAll = await ListAsync(aCancellationToken).ConfigureAwait(false);
        var vFound = vAll.FirstOrDefault(aFacts => aFacts.Model.Choice.ModelId == aChoice.ModelId)
            ?? throw ChatFailure.Of(StudioErrorCode.ModelNotReady, $"LM Studio does not have {aChoice.ModelId} any more. Choose a model again.");
        var vNow = vFound.Model.Choice;
        if ((aChoice.Format is { } vFormat && vFormat != vNow.Format) || (aChoice.Revision is { } vRevision && vRevision != vNow.Revision))
        {
            throw ChatFailure.Of(StudioErrorCode.ModelIncompatible, $"LM Studio now has another version of {aChoice.ModelId}: {Version(vNow)}, not {Version(aChoice)}. Choose the model again.");
        }

        return vFound;
    }

    public async IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        // How much memory the model takes in LM Studio is not known here, so what this app holds is let go first.
        await using var vTurn = objQueue is null ? null : await objQueue.EnterAsync(new HeavyModelWork
        {
            UserId = aAsk.UserId, ModelVersionId = "lm-studio:" + aAsk.Model.ModelId, Label = aAsk.Label,
        }, null, aCancellationToken).ConfigureAwait(false);

        // The list is read again now that the turn is here: another version may have been chosen in LM Studio while this waited.
        await FindAsync(aAsk.Model, aAsk.UserId, aCancellationToken).ConfigureAwait(false);
        await aAsk.CheckAsync(aCancellationToken).ConfigureAwait(false);
        using var vResponse = await AskAsync(aAsk, aCancellationToken).ConfigureAwait(false);
        await using var vStream = await vResponse.Content.ReadAsStreamAsync(aCancellationToken).ConfigureAwait(false);
        using var vReader = new StreamReader(vStream, Encoding.UTF8);
        var vCalls = new SortedDictionary<int, (string Id, string Name, StringBuilder Arguments)>();
        var (vEnded, vCutOff, vNamed) = (false, false, false);
        while (await LineAsync(vReader, aCancellationToken).ConfigureAwait(false) is { } vLine)
        {
            if (!vLine.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var vData = vLine[5..].Trim();
            if (vData == "[DONE]")
            {
                vEnded = true;
                break;
            }

            var vPart = Parse(vData);
            if (vPart["error"] is { } vError)
            {
                throw Broken(vError.ToJsonString());
            }

            vNamed |= NamesTheChosen(vPart, aAsk.Model);
            foreach (var vPiece in Pieces(vPart, vCalls))
            {
                yield return vNamed ? vPiece : throw Nameless(aAsk.Model);
            }

            var vReason = vPart["choices"]?.AsArray().FirstOrDefault()?["finish_reason"]?.ToString();
            vEnded |= vReason is not null;
            vCutOff |= vReason == "length";
        }

        if (!vEnded)
        {
            throw Broken("the stream ended without its end mark");
        }

        if (vCutOff)
        {
            throw ChatFailure.CutOff();
        }

        if (!vNamed && vCalls.Count > 0)
        {
            throw Nameless(aAsk.Model);
        }

        foreach (var (vId, vName, vArguments) in vCalls.Values)
        {
            yield return new ChatPiece(ChatPieceKind.Tool, Tool: new ChatToolAsk(vId, vName, vArguments.ToString()));
        }
    }

    private static IEnumerable<ChatPiece> Pieces(JsonObject aPart, SortedDictionary<int, (string Id, string Name, StringBuilder Arguments)> aCalls)
    {
        if (aPart["choices"]?.AsArray().FirstOrDefault()?["delta"] is JsonObject vDelta)
        {
            // Only what the provider itself marks as a summary for the user. Its raw thinking (reasoning_content, reasoning.text) is left out.
            foreach (var vDetail in vDelta["reasoning_details"] as JsonArray ?? [])
            {
                if (vDetail?["type"]?.ToString() == "reasoning.summary" && vDetail["summary"]?.ToString() is { Length: > 0 } vSummary)
                {
                    yield return new ChatPiece(ChatPieceKind.Summary, vSummary);
                }
            }

            foreach (var vCall in vDelta["tool_calls"] as JsonArray ?? [])
            {
                var vIndex = vCall?["index"]?.GetValue<int>() ?? 0;
                var vSoFar = aCalls.TryGetValue(vIndex, out var vKept) ? vKept : (Id: string.Empty, Name: string.Empty, Arguments: new StringBuilder());
                vSoFar.Arguments.Append(vCall?["function"]?["arguments"]?.ToString());
                aCalls[vIndex] = (vCall?["id"]?.ToString() is { Length: > 0 } vId ? vId : vSoFar.Id, vSoFar.Name + vCall?["function"]?["name"], vSoFar.Arguments);
            }

            if (vDelta["content"]?.ToString() is { Length: > 0 } vText)
            {
                yield return new ChatPiece(ChatPieceKind.Text, vText);
            }
        }

        if (aPart["usage"] is JsonObject vUsage)
        {
            yield return new ChatPiece(ChatPieceKind.Usage, InputTokens: vUsage["prompt_tokens"]?.GetValue<int>(), OutputTokens: vUsage["completion_tokens"]?.GetValue<int>());
        }
    }

    /// <summary>Whether this piece names the chosen model. A piece without a name says nothing; one with another name ends the answer.</summary>
    private static bool NamesTheChosen(JsonObject aPart, StudioChatModelChoice aChosen)
    {
        if (aPart["model"]?.ToString() is not { Length: > 0 } vModel)
        {
            return false;
        }

        // LM Studio may answer with whatever is loaded when it does not know the name. Only the chosen name, or it with the chosen variant
        // ("name@q4"), is taken: many models have a "q4". "name:2" is a second copy; LM Studio does not say of which variant, so it is refused too.
        var vVariant = aChosen.Revision is not { Length: > 0 } vRevision ? aChosen.ModelId
            : vRevision.StartsWith(aChosen.ModelId + "@", StringComparison.OrdinalIgnoreCase) ? vRevision : $"{aChosen.ModelId}@{vRevision}";
        return vModel == aChosen.ModelId || vModel.Equals(vVariant, StringComparison.OrdinalIgnoreCase) ? true
            : throw ChatFailure.Of(StudioErrorCode.ModelIncompatible, $"LM Studio answered with {vModel}, not with {aChosen.ModelId}. Its answer was not used. Load {aChosen.ModelId} in LM Studio or choose again.", true);
    }

    private static StudioContractException Nameless(StudioChatModelChoice aChosen) =>
        ChatFailure.Of(StudioErrorCode.ModelIncompatible, $"LM Studio did not say which model answered. Its answer was not used, because it may not be from {aChosen.ModelId}. Press Retry, or choose again.", true);

    private async Task<HttpResponseMessage> AskAsync(ChatAsk aAsk, CancellationToken aStop)
    {
        using var vRequest = new HttpRequestMessage(HttpMethod.Post, Address() + "/v1/chat/completions") { Content = JsonContent.Create(Body(aAsk)) };
        vRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        HttpResponseMessage vResponse;
        try
        {
            vResponse = await objClient.SendAsync(vRequest, HttpCompletionOption.ResponseHeadersRead, aStop).ConfigureAwait(false);
        }
        catch (HttpRequestException vException)
        {
            throw ChatFailure.Of(StudioErrorCode.ProviderUnreachable, Away, true, vException.Message, vException);
        }

        if (vResponse.IsSuccessStatusCode)
        {
            return vResponse;
        }

        using (vResponse)
        {
            var vWords = await vResponse.Content.ReadAsStringAsync(aStop).ConfigureAwait(false);
            throw vResponse.StatusCode == HttpStatusCode.NotFound
                ? ChatFailure.Of(StudioErrorCode.ModelNotReady, $"LM Studio cannot find {aAsk.Model.ModelId}. Choose the model again.", true, Short(vWords))
                : ChatFailure.Of(StudioErrorCode.EngineFailed, $"LM Studio could not answer with {aAsk.Model.ModelId} ({(int)vResponse.StatusCode}). Look at the model in LM Studio, then press Retry.", true, Short(vWords));
        }
    }

    private static JsonObject Body(ChatAsk aAsk)
    {
        var vBody = new JsonObject
        {
            ["model"] = aAsk.Model.ModelId,
            ["stream"] = true,
            ["stream_options"] = new JsonObject { ["include_usage"] = true },
            ["messages"] = new JsonArray(aAsk.Turns.Select(Turn).ToArray()),
        };
        if (aAsk.Effort is { } vEffort)
        {
            vBody["reasoning_effort"] = vEffort;
        }

        if (aAsk.Tools.Count > 0)
        {
            vBody["tools"] = new JsonArray(aAsk.Tools.Select(aTool => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = aTool.Name, ["description"] = aTool.Line, ["parameters"] = JsonNode.Parse(aTool.SchemaJson) },
            }).ToArray());
        }

        return vBody;
    }

    private static JsonNode Turn(ChatTurn aTurn)
    {
        var vTurn = new JsonObject { ["role"] = aTurn.Role };
        if (aTurn.Pictures.Count == 0)
        {
            vTurn["content"] = aTurn.Text;
        }
        else
        {
            var vParts = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = aTurn.Text });
            foreach (var vPicture in aTurn.Pictures)
            {
                vParts.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = $"data:{vPicture.MediaType};base64,{Convert.ToBase64String(vPicture.Bytes)}" } });
            }

            vTurn["content"] = vParts;
        }

        if (aTurn.Tools.Count > 0)
        {
            vTurn["tool_calls"] = new JsonArray(aTurn.Tools.Select(aTool => (JsonNode)new JsonObject
            {
                ["id"] = aTool.ProviderCallId, ["type"] = "function", ["function"] = new JsonObject { ["name"] = aTool.Name, ["arguments"] = aTool.ArgumentsJson },
            }).ToArray());
        }

        if (aTurn.ProviderCallId is { } vCallId)
        {
            vTurn["tool_call_id"] = vCallId;
        }

        return vTurn;
    }

    private async Task<IReadOnlyList<ChatModelFacts>> ListAsync(CancellationToken aStop)
    {
        var vAddress = Address();
        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aStop);
        vLimit.CancelAfter(ListLimit);
        try
        {
            var vList = await objClient.GetFromJsonAsync<JsonObject>(vAddress + "/api/v1/models", vLimit.Token).ConfigureAwait(false);
            return (vList?["models"] as JsonArray ?? []).OfType<JsonObject>().Where(aItem => aItem["type"]?.ToString() == "llm" && aItem["key"] is not null).Select(Facts).ToArray();
        }
        catch (Exception vException) when (vException is HttpRequestException or JsonException or InvalidOperationException || (vException is OperationCanceledException && !aStop.IsCancellationRequested))
        {
            throw ChatFailure.Of(StudioErrorCode.ProviderUnreachable, Away, true, vException.Message, vException);
        }
    }

    private static ChatModelFacts Facts(JsonObject aItem)
    {
        var vKey = aItem["key"]!.ToString();
        var vCan = aItem["capabilities"] as JsonObject;
        var vLoaded = (aItem["loaded_instances"] as JsonArray)?.FirstOrDefault()?["config"]?["context_length"]?.GetValue<int>();
        return new ChatModelFacts(new StudioChatModel
        {
            Choice = new StudioChatModelChoice
            {
                Provider = StudioChatProvider.LmStudio, ModelId = vKey, Format = aItem["format"]?.ToString(),
                Revision = aItem["selected_variant"]?.ToString() ?? aItem["quantization"]?["name"]?.ToString(),
            },
            Name = aItem["display_name"]?.ToString() ?? vKey,
            TakesPictures = vCan?["vision"]?.GetValue<bool>() == true,
            TakesTools = vCan?["trained_for_tool_use"]?.GetValue<bool>() == true,
            Efforts = (vCan?["reasoning"]?["allowed_options"] as JsonArray)?.Select(aOne => aOne!.ToString()).ToArray() ?? [],
        }, vLoaded ?? aItem["max_context_length"]?.GetValue<int>());
    }

    private string Address()
    {
        try
        {
            var vLocal = FilmHttp.Local(strAddress);
            return vLocal.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? vLocal[..^3] : vLocal;
        }
        catch (InvalidDataException vException)
        {
            throw ChatFailure.Of(StudioErrorCode.InvalidRequest, "The LM Studio address is not on this Mac, so nothing was sent. Use a localhost address.", false, null, vException);
        }
    }

    private static async Task<string?> LineAsync(StreamReader aReader, CancellationToken aStop)
    {
        try
        {
            return await aReader.ReadLineAsync(aStop).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is IOException or HttpRequestException)
        {
            throw Broken(vException.Message, vException);
        }
    }

    private static JsonObject Parse(string aData)
    {
        try
        {
            return JsonNode.Parse(aData) as JsonObject ?? new JsonObject();
        }
        catch (JsonException vException)
        {
            throw Broken(vException.Message, vException);
        }
    }

    private static StudioContractException Broken(string aDetail, Exception? aInner = null) =>
        ChatFailure.Of(StudioErrorCode.ProviderUnreachable, "The answer from LM Studio broke off. What was written is kept. Press Retry to ask again.", true, Short(aDetail), aInner);

    private static string Version(StudioChatModelChoice aChoice) => string.Join(" ", new[] { aChoice.Revision, aChoice.Format }.Where(aWord => !string.IsNullOrEmpty(aWord)));

    private static string Short(string aText) => aText.Length > 300 ? aText[..300] : aText;
}
