using System.Net;
using System.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Auth;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run 29 Dec 2026: after a power cut macOS opened TrStudio before the network was up. The sign-in page asked once for the
/// kept sign-in, got "Sign-in service unreachable" and never asked again. It now asks again by itself and says so.
/// </summary>
public class SignInRetryTests : BunitContext
{
    private readonly FakeApi objApi = new();

    public SignInRetryTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(objApi) { BaseAddress = new Uri("http://localhost") });
        Services.AddSingleton(vFactory);
        Services.AddSingleton(Substitute.For<IAuthSession>());
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
        objApi.Answer("GET", "/api/v1/local-store", HttpStatusCode.OK, "{}");
        objApi.Answer("GET", ApiRoutes.Auth + "/sign-in-settings", HttpStatusCode.OK, "{\"configured\":true}");
    }

    [Fact(DisplayName = "REQ-FN-101 the kept sign-in is asked for again by itself while the sign-in service cannot be reached")]
    public void AskedAgainWhileUnreachable()
    {
        const string vUnreachable = "{\"title\":\"SIGN_IN_UNREACHABLE\",\"detail\":\"The sign-in service (AppManager) cannot be reached.\"}";
        var vAnswers = new Queue<(HttpStatusCode, string)>([(HttpStatusCode.ServiceUnavailable, vUnreachable), (HttpStatusCode.ServiceUnavailable, vUnreachable), (HttpStatusCode.NoContent, "")]);
        objApi.Handle("POST", ApiRoutes.Auth + "/resume", () => vAnswers.Count > 1 ? vAnswers.Dequeue() : vAnswers.Peek());

        var vCut = Render<Login>(aParams => aParams.Add(aPage => aPage.RetryMilliseconds, 40));

        vCut.WaitForAssertion(() => Assert.Contains("tries again by itself", vCut.Find("[data-testid='text-sign-in-retrying']").TextContent));
        Assert.NotNull(vCut.Find("[data-testid='alert-sign-in-unreachable']"));
        vCut.WaitForAssertion(() => Assert.Empty(vCut.FindAll("[data-testid='alert-sign-in-unreachable']")), TimeSpan.FromSeconds(5));
        Assert.Equal(3, objApi.Count("POST", ApiRoutes.Auth + "/resume"));
    }

    [Fact(DisplayName = "REQ-FN-101 an ended sign-in is not asked for again")]
    public void EndedIsNotAskedAgain()
    {
        objApi.Answer("POST", ApiRoutes.Auth + "/resume", HttpStatusCode.Unauthorized, "{\"title\":\"SIGN_IN_ENDED\",\"detail\":\"Your kept sign-in has ended. Sign in again.\"}");

        var vCut = Render<Login>(aParams => aParams.Add(aPage => aPage.RetryMilliseconds, 20));

        vCut.WaitForAssertion(() => Assert.Contains("ended", vCut.Markup));
        Thread.Sleep(200);
        Assert.Equal(1, objApi.Count("POST", ApiRoutes.Auth + "/resume"));
        Assert.Empty(vCut.FindAll("[data-testid='text-sign-in-retrying']"));
    }

    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<(HttpStatusCode Status, string Body)>> objHandlers = new();
        private readonly List<string> objCalls = new();

        public void Answer(string aMethod, string aPath, HttpStatusCode aStatus, string aBody) => objHandlers[aMethod + " " + aPath] = () => (aStatus, aBody);

        public void Handle(string aMethod, string aPath, Func<(HttpStatusCode, string)> aHandler) => objHandlers[aMethod + " " + aPath] = aHandler;

        public int Count(string aMethod, string aPath)
        {
            lock (objCalls)
            {
                return objCalls.Count(aCall => aCall == aMethod + " " + aPath);
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vKey = aRequest.Method + " " + aRequest.RequestUri!.AbsolutePath;
            lock (objCalls)
            {
                objCalls.Add(vKey);
            }

            if (!objHandlers.TryGetValue(vKey, out var vHandler))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            var (vStatus, vBody) = vHandler();
            return Task.FromResult(new HttpResponseMessage(vStatus) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }
}
