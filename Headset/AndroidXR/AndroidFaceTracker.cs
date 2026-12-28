using Edrakon.Helpers;
using Edrakon.Structs;
using Edrakon.Wrappers;
using Silk.NET.Core;
using Silk.NET.OpenXR;

namespace Edrakon.Headsets;

public class AndroidFaceTracker : IDisposable
{
    public const int ParameterCount = 68;
    public const int RegionConfidenceCount = 3;

    // Can copy first 63 params from FB2 set
    public const int SharedParameterCount = 63;


    public const int LowerRegion = 0;
    public const int LeftUpperRegion = 1;
	public const int RightUpperRegion = 2;

	private const int MetaFaceParameterCount = 70;

    public Action<object?, int>? Logger;

    public readonly XRInstance Instance;
    public readonly XRSession Session;


    private PtrFuncTyped<XrCreateFaceTrackerANDROID> xrCreateFaceTrackerANDROID;
    private PtrFuncTyped<XrDestroyFaceTrackerANDROID> xrDestroyFaceTrackerANDROID;
    private PtrFuncTyped<XrGetFaceStateANDROID> xrGetFaceStateANDROID;


    private FaceTrackerANDROID tracker;
    private MetaFaceInfo faceInfo;
    private readonly float[] parameters = new float[ParameterCount];
    private readonly float[] regionConfidences = new float[RegionConfidenceCount];


    public AndroidFaceTracker(XRInstance instance, XRSession session)
    {
        Instance = instance;
        Session = session;
    }


    public void Initialize()
    {
        xrCreateFaceTrackerANDROID = Instance.GetXRFunction<XrCreateFaceTrackerANDROID>(nameof(xrCreateFaceTrackerANDROID));
        xrDestroyFaceTrackerANDROID = Instance.GetXRFunction<XrDestroyFaceTrackerANDROID>(nameof(xrDestroyFaceTrackerANDROID));
        xrGetFaceStateANDROID = Instance.GetXRFunction<XrGetFaceStateANDROID>(nameof(xrGetFaceStateANDROID));


        FaceTrackerCreateInfoANDROID faceTrackerInfo = XRStructHelper.Get<FaceTrackerCreateInfoANDROID>();

        xrCreateFaceTrackerANDROID.Call(Session.session, ref faceTrackerInfo, ref tracker).ThrowIfNotSuccess("Failed to create Android XR face tracker.");
    }


	public ref MetaFaceInfo GetBlendshapes()
	{
		FaceStateGetInfoANDROID getInfo = XRStructHelper.Get<FaceStateGetInfoANDROID>();
		getInfo.Time = Instance.Time;

		FaceStateANDROID faceState = XRStructHelper.Get<FaceStateANDROID>();
		faceState.ParametersCapacityInput = ParameterCount;
		faceState.RegionConfidencesCapacityInput = RegionConfidenceCount;

		bool gotNewData = false;

		unsafe
		{
			fixed (float* parametersPtr = parameters)
			fixed (float* confidencesPtr = regionConfidences)
			{
				faceState.Parameters = parametersPtr;
				faceState.RegionConfidences = confidencesPtr;

				Result result = xrGetFaceStateANDROID.Call(tracker, ref getInfo, ref faceState);

				if (result != Result.Success && result != Result.SessionLossPending)
					Log($"Failed to get Android XR face state: {result}", 1);
				else
					gotNewData = (Bool32)faceState.IsValid && faceState.FaceTrackingState == FaceTrackingStateANDROID.TrackingAndroid;
			}
		}

		if (!gotNewData)
			return ref faceInfo;

		unsafe
		{
			fixed (MetaFaceParameters* faceParametersPtr = &faceInfo.FaceParameters)
			fixed (MetaFaceConfidences* faceConfidencesPtr = &faceInfo.FaceConfidences)
			fixed (float* src = parameters)
			{
				float* dst = (float*)faceParametersPtr;

				for (int i = 0; i < SharedParameterCount; i++)
					dst[i] = src[i];

				for (int i = SharedParameterCount; i < MetaFaceParameterCount; i++)
					dst[i] = 0f;
				dst[68] = src[63]; // FB TongueOut <- Android TongueOut

				// adapt Android Lower/LeftUpper/RightUpper to FB Upper/Lower
				float* conf = (float*)faceConfidencesPtr;
				conf[0] = regionConfidences[LowerRegion];
				conf[1] = Math.Max(regionConfidences[LeftUpperRegion], regionConfidences[RightUpperRegion]);
			}
		}

		return ref faceInfo;
	}


    private void Log(object? message = null, int logLevel = 0) => Logger?.Invoke(message, logLevel);


    public void Dispose()
    {
        GC.SuppressFinalize(this);

        xrDestroyFaceTrackerANDROID.Call(tracker);

        xrCreateFaceTrackerANDROID.Dispose();
        xrDestroyFaceTrackerANDROID.Dispose();
        xrGetFaceStateANDROID.Dispose();
    }
}


public delegate Result XrCreateFaceTrackerANDROID(Session session, ref FaceTrackerCreateInfoANDROID createInfo, ref FaceTrackerANDROID faceTracker);
public delegate Result XrGetFaceStateANDROID(FaceTrackerANDROID faceTracker, ref FaceStateGetInfoANDROID getInfo, ref FaceStateANDROID faceStateOutput);
public delegate Result XrDestroyFaceTrackerANDROID(FaceTrackerANDROID faceTracker);
