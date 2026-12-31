using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>The "From ComfyUI" card on the import screen, rendered over a fake engine: the list, the import, and the Mac note.</summary>
public class AdminComfyFromComfyPageTests : BunitContext
{
    private readonly FakeApi objApi = new();

    public AdminComfyFromComfyPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(objApi) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
        objApi.Json($"{ApiRoutes.Comfy}/workflows", new List<object>());
    }

    [Fact]
    public async Task ListsWhatComfyUiHas_ImportsOne_AndNamesTheMacFix()
    {
        objApi.Json($"{ApiRoutes.Comfy}/sources", new ComfyWorkflowSourceList
        {
            Connected = true,
            Message = "2 workflows in this ComfyUI.",
            Items = new()
            {
                new() { Source = "saved", Name = "mine.json", Title = "mine", Group = "Saved in ComfyUI" },
                new() { Source = "template", Name = "video_wan2_2_5B_ti2v", Title = "Wan 2.2 5B", Group = "Video" }
            }
        });
        objApi.Json($"{ApiRoutes.Comfy}/fetch", new ComfyConvertResult { Ok = true, Format = "ui", Name = "video_wan2_2_5B_ti2v", WorkflowJson = ComfyFixtures.Text("expected_wan.json").Replace("umt5_xxl_fp16", "umt5_xxl_fp8_e4m3fn_scaled") });
        objApi.Json($"{ApiRoutes.Comfy}/choices", new ComfyChoicesResult
        {
            Connected = true,
            Inputs = new()
            {
                new()
                {
                    NodeInput = "38.clip_name", ClassType = "CLIPLoader", InputName = "clip_name", Current = "umt5_xxl_fp8_e4m3fn_scaled.safetensors",
                    Choices = new() { "umt5_xxl_fp16.safetensors", "umt5_xxl_fp8_e4m3fn_scaled.safetensors" },
                    Suggested = "umt5_xxl_fp16.safetensors", Reason = "umt5_xxl_fp8_e4m3fn_scaled fails on a Mac; umt5_xxl_fp16 is installed."
                }
            },
            Suggested = new()
            {
                new() { ParamKey = "6.text", Key = "prompt", Type = "text", Required = true },
                new() { ParamKey = "56.image", Key = "sourceAssetId", Type = "image", Required = true }
            }
        });

        var vCut = Render<AdminComfy>();
        vCut.Find("[data-testid='btn-load-sources']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("2 workflows in this ComfyUI.", vCut.Find("[data-testid='sources-message']").TextContent));

        typeof(AdminComfy).GetField("objPickedSource", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(vCut.Instance, "template|video_wan2_2_5B_ti2v");
        await vCut.InvokeAsync(() => { });
        vCut.Render();
        vCut.Find("[data-testid='btn-import-from-comfyui']").Click();

        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='card-change-a-value']")));
        var vNote = vCut.Find("[data-testid='choice-note']").TextContent;
        Assert.Contains("fails on a Mac; umt5_xxl_fp16 is installed.", vNote);
        Assert.Contains("Changed to umt5_xxl_fp16.safetensors", vNote);
        // The workflow the page will save now names the file that works.
        var vJson = (string)typeof(AdminComfy).GetField("objWorkflowJson", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vCut.Instance)!;
        Assert.Contains("\"clip_name\": \"umt5_xxl_fp16.safetensors\"", vJson);
        Assert.Contains("prompt, sourceAssetId", vCut.Find("[data-testid='purpose-note']").TextContent);
        Assert.NotNull(vCut.Find("[data-testid='select-use-as']"));
    }

    [Fact]
    public void WithNoComfyUi_TheListSaysSoInPlainWords()
    {
        objApi.Json($"{ApiRoutes.Comfy}/sources", new ComfyWorkflowSourceList { Connected = false, Message = "No ComfyUI is connected. Connect one in Hardware and Setup first." });

        var vCut = Render<AdminComfy>();
        vCut.Find("[data-testid='btn-load-sources']").Click();

        vCut.WaitForAssertion(() => Assert.Contains("No ComfyUI is connected", vCut.Find("[data-testid='sources-message']").TextContent));
    }

    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, string> objBodies = new();

        public void Json(string aPath, object aBody) => objBodies[aPath] = JsonSerializer.Serialize(aBody);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
            => Task.FromResult(objBodies.TryGetValue(aRequest.RequestUri!.AbsolutePath, out var vBody)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
