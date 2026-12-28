using System.Diagnostics.CodeAnalysis;
using Edrakon.Logging;
using Edrakon.Wrappers;
using Silk.NET.OpenXR;
using KoboldOSC;
using System.Net;
using System.Numerics;
using KoboldOSC.Messages;
using Edrakon.Helpers;
using Edrakon.Structs;
using KoboldOSC.Server;

namespace Edrakon.Headsets;


public class AndroidXR(int port) : IHeadset
{
    public const string HEADSET_VERSION         = "0.0.1";
    public const string HEADSET_APP_NAME        = "Android XR face & eye tracking bridge via Edrakon";
    public const string HEADLESS_EXTENSION      = "XR_MND_headless";
    public const string TIMESPEC_EXTENSION      = "XR_KHR_convert_timespec_time";
    public const string EYE_GAZE_EXTENSION      = "XR_EXT_eye_gaze_interaction";
    public const string ANDROID_FACE_EXTENSION  = "XR_ANDROID_face_tracking";
    public const float  UPDATES_PER_SECOND      = 1000f;
    public const float  UPDATES_DELAY           = 1f / UPDATES_PER_SECOND;
    private string[] requiredExtensions         = [EYE_GAZE_EXTENSION, HEADLESS_EXTENSION, ANDROID_FACE_EXTENSION, TIMESPEC_EXTENSION];



    public Action<object?, int>? Logger;



    public readonly IPEndPoint      TempEndpoint = new(IPAddress.Loopback, port);
    public static readonly Version  TargetOpenXRVersion = new(1, 0, 0);
    public static readonly string   AppName = "Android XR bridge via Edrakon";
    public static readonly Version  AppVersion = new(0, 0, 1);



    [AllowNull]
    private XRSession session;

    [AllowNull]
    private XRInstance instance;

    [AllowNull]
    private ExtEyeTracker eyeTracker;

    [AllowNull]
    private AndroidFaceTracker faceTracker;

    [AllowNull]
    private KOscSender sender;



    [AllowNull]
    private SimpleXRWrapper wrapper;

    [AllowNull]
    private Task runTask;



    [AllowNull]
    private CancellationTokenSource tokenSource;
    private CancellationToken token;
    private static readonly TimeSpan delay = TimeSpan.FromSeconds(UPDATES_DELAY);
    private bool disposed;



    public void Initialize()
    {
        ThrowIfDisposed();

        Log("Initializing Android XR headset...");

        wrapper = new();

        if (!HasRequiredExtensions(out var unsupported))
            throw new NotImplementedException($"Required extensions are missing from the current OpenXR runtime! Missing extensions: {string.Join(", ", unsupported)}");

        Log("All required OpenXR extensions are available!");


        instance = wrapper.CreateInstance(TargetOpenXRVersion, AppName, AppVersion, extensions: requiredExtensions);
        Log("Created OpenXR instance.");

        session = instance.CreateSession();
        session.Begin();
        Log("Created session.");

        faceTracker = new(instance, session);

        faceTracker.Initialize();
        Log("Initialized face tracker.");


        eyeTracker = new(instance, session);
        eyeTracker.Logger = (obj, level) => EdraLogger.Log(obj, (LogLevel)level);
        Log("Initialized eye tracker.");


        Log($"Opening sender to endpoint: {TempEndpoint}");
        sender = new(TempEndpoint);
        sender.Logger = (msg, level) => EdraLogger.Log(msg, (LogLevel)level);
        sender.Open();

        tokenSource = new();
        token = tokenSource.Token;
    }



    public async Task Run()
    {
        ThrowIfDisposed();
        Log("Starting Android XR face tracking bridge.");
        runTask = Task.Run(RunTask);
        await runTask;
    }



    private async Task RunTask()
    {
        ThrowIfDisposed();
        for (;;)
        {
            if (token.IsCancellationRequested)
                break;

            ref MetaFaceInfo faceParams = ref faceTracker.GetBlendshapes();

            session.SyncActions(eyeTracker.Actions);
            Serialize(sender, ref faceParams);

            await Task.Delay(delay);
        }
    }



    private void Serialize(KOscSender sender, ref MetaFaceInfo faceInfo)
    {
        ThrowIfDisposed();
        SteamLinkOsc.SendFaceData(sender, eyeTracker, in faceInfo);
    }


    public void Stop()
    {
        Log("Shutting down Android XR face tracking bridge.");
        tokenSource.Cancel();
        runTask.Wait();
        Log("Android XR face tracking bridge shutdown complete!");
    }


    private bool HasRequiredExtensions([NotNullWhen(false)] out List<string>? unsupported)
    {
        unsupported = [];
        var allExts = wrapper.AllExtensions;
        foreach (string ext in requiredExtensions)
        {
            if (!allExts.Contains(ext))
                unsupported.Add(ext);
        }
        if (unsupported.Count > 0)
            return false;

        unsupported = null;
        return true;
    }


    public void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);


    private void Log(object? message = null, int logLevel = 0) => Logger?.Invoke(message, logLevel);


    public void Dispose()
    {
        if (disposed)
            return;

        Log("Disposing of Android XR device.", 3);
        GC.SuppressFinalize(this);
        Stop();

        sender.Dispose();
        faceTracker.Dispose();
        session.Dispose();
        instance.Dispose();

        Log("Android XR device disposal success!", 3);
    }
}
