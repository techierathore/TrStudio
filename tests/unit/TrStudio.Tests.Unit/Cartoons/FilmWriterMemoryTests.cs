using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Found on 23 Dec 2026: left to itself LM Studio gave the writing model a million-token memory, 48 GB, and the Mac began to swap.</summary>
public sealed class FilmWriterMemoryTests
{
    [Theory(DisplayName = "REQ-FN-183 AModelOnDiskIsLoadedWithASmallMemoryAndALoadedOneIsLeftAlone")]
    [InlineData("[]", true)]
    [InlineData("[{\"id\":\"writer\"}]", false)]
    public async Task AModelOnDiskIsLoadedWithASmallMemory(string aLoaded, bool aLoads)
    {
        using var vLocal = LocalListener.Start();
        var vRoot = vLocal.Root;
        var vServer = vLocal.Listener;
        var vCalls = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var vServing = Task.Run(async () =>
        {
            while (true)
            {
                var vCall = await vServer.GetContextAsync();
                using var vReader = new StreamReader(vCall.Request.InputStream);
                var vBody = await vReader.ReadToEndAsync();
                var vPath = vCall.Request.Url!.AbsolutePath;
                vCalls.Enqueue(vPath + (vPath.EndsWith("/load", StringComparison.Ordinal) ? " " + vBody : ""));
                vCall.Response.StatusCode = vPath.EndsWith("/completions", StringComparison.Ordinal) ? 500 : 200;
                await vCall.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"models\":[{\"type\":\"llm\",\"key\":\"writer\",\"loaded_instances\":" + aLoaded + "}]}"));
                vCall.Response.Close();
            }
        });
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Film:Writer"] = vRoot + "/v1", ["Film:Model"] = "writer" }).Build();
        using var vHttp = new FilmHttp();
        var vWriter = new FilmWriter(vSettings, Substitute.For<IRegistryRepository>(), Substitute.For<IAppSettingStore>(), vHttp);

        await Assert.ThrowsAsync<InvalidDataException>(() => vWriter.WriteAsync("A potter looks for her glasses.", null, "35 mm", null, default));

        Assert.Equal(aLoads, vCalls.Contains("/api/v1/models/load {\"model\":\"writer\",\"context_length\":32768}"));
        Assert.Equal("/v1/chat/completions", vCalls.Last());
        vServer.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => vServing);
    }

    /// <summary>
    /// Owner run of 31 Dec 2026: Gemma 4 in LM Studio thought through all 6,144 tokens although thinking was turned off, wrote no answer,
    /// and the run stopped on "ExpectedJsonTokens Path: $ | LineNumber: 0". The stop now says in plain words what happened and what to do.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-183 a writing model that only thinks and writes nothing is named in a plain line")]
    public async Task AModelThatOnlyThinksIsNamedPlainly()
    {
        using var vLocal = LocalListener.Start();
        var vServer = vLocal.Listener;
        var vServing = Task.Run(async () =>
        {
            while (true)
            {
                var vCall = await vServer.GetContextAsync();
                var vPath = vCall.Request.Url!.AbsolutePath;
                var vAnswer = vPath.EndsWith("/completions", StringComparison.Ordinal)
                    ? "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"reasoning_content\":\"Papa stands at the right...\"},\"finish_reason\":\"length\"}],\"usage\":{\"completion_tokens\":6144,\"completion_tokens_details\":{\"reasoning_tokens\":6141}}}"
                    : "{\"models\":[{\"type\":\"llm\",\"key\":\"writer\",\"loaded_instances\":[{\"id\":\"writer\"}]}]}";
                await vCall.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(vAnswer));
                vCall.Response.Close();
            }
        });
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Film:Writer"] = vLocal.Root + "/v1", ["Film:Model"] = "writer" }).Build();
        using var vHttp = new FilmHttp();
        var vWriter = new FilmWriter(vSettings, Substitute.For<IRegistryRepository>(), Substitute.For<IAppSettingStore>(), vHttp);

        var vStop = await Assert.ThrowsAsync<InvalidDataException>(() => vWriter.WriteAsync("A potter looks for her glasses.", null, "35 mm", null, default));

        Assert.DoesNotContain("ExpectedJsonTokens", vStop.Message, StringComparison.Ordinal);
        Assert.Contains("writer", vStop.Message, StringComparison.Ordinal);
        Assert.Contains("thinking", vStop.Message, StringComparison.Ordinal);
        Assert.Contains("Registry & Providers", vStop.Message, StringComparison.Ordinal);
        vServer.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => vServing);
    }

    /// <summary>Owner run 29 Dec 2026: a story with no timings (reel-06) got 0 seconds for every shot from three local models, and every plan was refused.</summary>
    [Fact(DisplayName = "REQ-FN-183 the writer is told and held to a shot length of 1 to 60 whole seconds and to naming every sheet")]
    public async Task TheWriterIsHeldToAShotLength()
    {
        using var vLocal = LocalListener.Start();
        var vRoot = vLocal.Root;
        var vServer = vLocal.Listener;
        var vAsked = string.Empty;
        var vServing = Task.Run(async () =>
        {
            while (true)
            {
                var vCall = await vServer.GetContextAsync();
                using var vReader = new StreamReader(vCall.Request.InputStream);
                var vBody = await vReader.ReadToEndAsync();
                var vPath = vCall.Request.Url!.AbsolutePath;
                if (vPath.EndsWith("/completions", StringComparison.Ordinal))
                    vAsked = vBody;
                vCall.Response.StatusCode = vPath.EndsWith("/completions", StringComparison.Ordinal) ? 500 : 200;
                await vCall.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"models\":[{\"type\":\"llm\",\"key\":\"writer\",\"loaded_instances\":[{\"id\":\"writer\"}]}]}"));
                vCall.Response.Close();
            }
        });
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Film:Writer"] = vRoot + "/v1", ["Film:Model"] = "writer" }).Build();
        using var vHttp = new FilmHttp();
        var vWriter = new FilmWriter(vSettings, Substitute.For<IRegistryRepository>(), Substitute.For<IAppSettingStore>(), vHttp);

        await Assert.ThrowsAsync<InvalidDataException>(() => vWriter.WriteAsync("A potter looks for her glasses.", null, "35 mm", null, default));

        var vRequest = System.Text.Json.Nodes.JsonNode.Parse(vAsked)!;
        Assert.Contains("length in seconds, a whole number from 2 to 15", vRequest["messages"]![0]!["content"]!.ToString());
        Assert.Contains("must appear in the names of at least one sequence", vRequest["messages"]![0]!["content"]!.ToString());
        var vText = vRequest["response_format"]!.ToJsonString();
        Assert.Contains("\"seconds\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":60}", vText);
        vServer.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => vServing);
    }

    [Theory(DisplayName = "REQ-NFR-035 a model already loaded by someone else is not unloaded")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AModelLoadedBySomeoneElseIsNotUnloaded(bool aAlreadyLoaded, bool aUnloads)
    {
        using var vLocal = LocalListener.Start();
        var vRoot = vLocal.Root;
        var vServer = vLocal.Listener;
        var vCalls = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var vLoaded = aAlreadyLoaded;
        var vServing = Task.Run(async () =>
        {
            while (true)
            {
                var vCall = await vServer.GetContextAsync();
                var vPath = vCall.Request.Url!.AbsolutePath;
                vCalls.Enqueue(vPath);
                vLoaded = (vLoaded || vPath.EndsWith("/models/load", StringComparison.Ordinal)) && !vPath.EndsWith("/unload", StringComparison.Ordinal);
                vCall.Response.StatusCode = vPath.EndsWith("/completions", StringComparison.Ordinal) ? 500 : 200;
                var vInstances = vLoaded ? "[{\"id\":\"writer\"}]" : "[]";
                await vCall.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"models\":[{\"type\":\"llm\",\"key\":\"writer\",\"loaded_instances\":" + vInstances + "}]}"));
                vCall.Response.Close();
            }
        });
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Film:Writer"] = vRoot + "/v1", ["Film:Model"] = "writer" }).Build();
        using var vHttp = new FilmHttp();
        var vWriter = new FilmWriter(vSettings, Substitute.For<IRegistryRepository>(), Substitute.For<IAppSettingStore>(), vHttp);
        await Assert.ThrowsAsync<InvalidDataException>(() => vWriter.WriteAsync("A potter looks for her glasses.", null, "35 mm", null, default));

        await vWriter.FreeAsync(default);

        Assert.Equal(aUnloads, vCalls.Contains("/api/v1/models/unload"));
        vServer.Stop();
        await Assert.ThrowsAnyAsync<Exception>(() => vServing);
    }
}
