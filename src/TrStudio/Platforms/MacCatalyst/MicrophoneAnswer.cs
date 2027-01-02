using Foundation;
using WebKit;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>
/// Answers the web view's own question about the microphone (BRD-380, the Talk button of Voice studio), so that only macOS asks the person: yes for
/// the app's own page and for sound alone, no for everything else. What the page asks with alert, confirm and prompt goes on to MAUI's delegate.
/// </summary>
/// <param name="aBefore">The delegate MAUI gave the web view.</param>
internal sealed class MicrophoneAnswer(IWKUIDelegate? aBefore) : WKUIDelegate
{
    /// <summary>Puts the answer on a web view.</summary>
    /// <param name="aWebView">The app's web view.</param>
    /// <returns>The delegate; the web view does not keep it, so the caller must.</returns>
    public static MicrophoneAnswer Attach(WKWebView aWebView)
    {
        var vAnswer = new MicrophoneAnswer(aWebView.UIDelegate);
        aWebView.UIDelegate = vAnswer;
        return vAnswer;
    }

    /// <inheritdoc />
    public override void RequestMediaCapturePermission(WKWebView webView, WKSecurityOrigin origin, WKFrameInfo frame, WKMediaCaptureType type, Action<WKPermissionDecision> decisionHandler)
        => decisionHandler(type == WKMediaCaptureType.Microphone && frame.MainFrame && origin.Protocol == "app" && webView.Url is { Scheme: "app" } vPage && vPage.Host == origin.Host
            ? WKPermissionDecision.Grant
            : WKPermissionDecision.Deny);

    /// <inheritdoc />
    public override void RunJavaScriptAlertPanel(WKWebView webView, string message, WKFrameInfo frame, Action completionHandler)
    {
        if (aBefore is null)
        {
            completionHandler();
            return;
        }

        aBefore.RunJavaScriptAlertPanel(webView, message, frame, completionHandler);
    }

    /// <inheritdoc />
    public override void RunJavaScriptConfirmPanel(WKWebView webView, string message, WKFrameInfo frame, Action<bool> completionHandler)
    {
        if (aBefore is null)
        {
            completionHandler(false);
            return;
        }

        aBefore.RunJavaScriptConfirmPanel(webView, message, frame, completionHandler);
    }

    /// <inheritdoc />
    public override void RunJavaScriptTextInputPanel(WKWebView webView, string prompt, string? defaultText, WKFrameInfo frame, Action<string> completionHandler)
    {
        if (aBefore is null)
        {
            completionHandler(string.Empty);
            return;
        }

        aBefore.RunJavaScriptTextInputPanel(webView, prompt, defaultText, frame, completionHandler);
    }
}
