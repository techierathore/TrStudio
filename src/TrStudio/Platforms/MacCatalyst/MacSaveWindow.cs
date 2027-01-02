using System.Runtime.InteropServices;
using Foundation;
using ObjCRuntime;
using TrStudioUI.Services;
using UIKit;
using UniformTypeIdentifiers;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>
/// The Mac's own save window (Save the film). It asks by itself before it lets a file be replaced, and its answer is the right to write that one file.
/// UIKit's document picker is not used: there the system copies the file itself, straight to the chosen place, and nothing could be checked before the old file is gone.
/// </summary>
public sealed class MacSaveWindow : ISaveWindow
{
    /// <inheritdoc />
    public Task<ISavePlace?> AskAsync(string aName)
    {
        var vAnswer = new TaskCompletionSource<ISavePlace?>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Through the run loop and not the main queue, as the folder window: the panel has a loop of its own.
        UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
        {
            try
            {
                vAnswer.TrySetResult(Ask(aName));
            }
            catch (Exception vFailed)
            {
                vAnswer.TrySetException(vFailed);
            }
        });
        return vAnswer.Task;
    }

    private static Place? Ask(string aName)
    {
        // Without the right to write what the person picks (com.apple.security.files.user-selected.read-write) macOS gives no such panel.
        var vPanel = Runtime.GetNSObject(SendForObject(Class.GetHandle("NSSavePanel"), Selector.GetHandle("savePanel"))) ?? throw new InvalidOperationException("The Mac gave no save window.");
        void Set(string aKey, NSObject aValue) => vPanel.SetValueForKey(aValue, new NSString(aKey));
        Set("title", new NSString("Save the film"));
        Set("message", new NSString("Choose where a copy of the film goes. The film in TrStudio stays."));
        Set("nameFieldStringValue", new NSString(aName));
        Set("allowedContentTypes", NSArray.FromNSObjects(UTTypes.Mpeg4Movie));
        Set("canCreateDirectories", NSNumber.FromBoolean(true));

        const nint cChosen = 1;
        return SendForNumber(vPanel.Handle, Selector.GetHandle("runModal")) == cChosen && vPanel.ValueForKey(new NSString("URL")) is NSUrl { Path.Length: > 0 } vUrl ? new Place(vUrl) : null;
    }

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendForObject(IntPtr aReceiver, IntPtr aSelector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint SendForNumber(IntPtr aReceiver, IntPtr aSelector);

    /// <summary>
    /// The chosen file. The sandbox opens this one name and not its folder, so the copy is not written beside it but in the folder macOS itself keeps on the
    /// same disk for a file that is to take another one's place; from there the swap is one step.
    /// </summary>
    private sealed class Place : ISavePlace
    {
        private readonly NSUrl objUrl;
        private readonly bool objStarted;
        private NSUrl? objFolder;

        public Place(NSUrl aUrl)
        {
            objUrl = aUrl;
            Path = aUrl.Path!;
            objStarted = aUrl.StartAccessingSecurityScopedResource();
            Replaces = File.Exists(Path);
        }

        public string Path { get; }

        public bool Replaces { get; }

        public string Temporary => System.IO.Path.Combine((objFolder ??= Folder()).Path!, "film.mp4");

        public void Swap()
        {
            var vCopy = NSUrl.CreateFileUrl(Temporary, false, null);
            NSError? vNo;
            var vDone = Replaces && File.Exists(Path)
                ? NSFileManager.DefaultManager.Replace(objUrl, vCopy, null, NSFileManagerItemReplacementOptions.UsingNewMetadataOnly, out _, out vNo)
                : NSFileManager.DefaultManager.Move(vCopy, objUrl, out vNo);
            if (!vDone)
            {
                throw Refused(vNo);
            }
        }

        public void Dispose()
        {
            if (objFolder is not null)
            {
                NSFileManager.DefaultManager.Remove(objFolder, out _);
            }

            if (objStarted)
            {
                objUrl.StopAccessingSecurityScopedResource();
            }
        }

        private NSUrl Folder() => NSFileManager.DefaultManager.GetUrl(NSSearchPathDirectory.ItemReplacementDirectory, NSSearchPathDomain.User, objUrl, true, out var vNo) ?? throw Refused(vNo);

        private static Exception Refused(NSError? aError)
        {
            // NSCocoaErrorDomain: 513 is no right to write, 640 a full disk, 642 a disk that can only be read.
            return aError?.Code switch
            {
                513 => new UnauthorizedAccessException(aError.LocalizedDescription),
                640 => new IOException(aError.LocalizedDescription, 28),
                642 => new IOException(aError.LocalizedDescription, 30),
                _ => new IOException(aError?.LocalizedDescription ?? "the Mac gave no reason"),
            };
        }
    }
}
