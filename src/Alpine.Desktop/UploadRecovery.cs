using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum RecoveryExercise { None, CloseDuringUpload, RecoverDuringUpload, FailRecreation }

internal sealed class UploadRecovery(RecoveryExercise exercise)
{
    private FrameResourceLabel upload;
    private GpuCommands staleCommands;
    private int uploadSlot;
    private string? texture;
    private int bytes;
    private string? fenceAtRetirement;
    private bool staleCommandsPending;

    public RecoveryExercise Exercise => exercise;
    public bool UploadQueued { get; private set; }
    public UploadInjection? Injection { get; private set; }
    public bool CloseRequested => Injection is not null && exercise == RecoveryExercise.CloseDuringUpload;
    public bool LossRequested => Injection is not null && !CloseRequested && RecreationAttempts == 0;
    public int RecreationAttempts { get; private set; }
    public bool LateWorkRejected { get; private set; }
    public bool RestartRequired { get; private set; }
    public double LossTeardownMilliseconds { get; set; }
    public double ShutdownMilliseconds { get; set; }
    public List<RecoveryDevice> Devices { get; } = [];
    public string? FenceAtRetirement => fenceAtRetirement;

    public void QueueUpload() => UploadQueued = true;

    public void RecordUpload(DesktopClearRenderer.FrameContext context, string name, int stagingBytes)
    {
        UploadQueued = false;
        upload = context.Submission;
        uploadSlot = context.Slot;
        texture = name;
        bytes = stagingBytes;
        context.TrackCompletion(completed => fenceAtRetirement = completed ? "signaled" :
            Injection is null ? "submissionFailed" : "discardedAfterLoss");
    }

    public void AfterSubmit(DesktopClearRenderer renderer, IDesktopFramePlatform platform,
        DesktopClearRenderer.FrameContext context, GpuCommands commands, Action queueClose)
    {
        if (Injection is null && context.Submission == upload)
        {
            var complete = platform.IsComplete(context.Fence!.Value);
            Injection = new(upload.Generation, uploadSlot, upload.Id, context.FenceId, texture!, bytes, QueuedCpuUploads: 0,
                SubmittedGpuUploads: 1, complete ? "signaled" : "unsignaled", OverlapObserved: !complete);
            if (CloseRequested)
                queueClose();
            else
                staleCommands = commands;
        }
        else if (RecreationAttempts == 1 && context.Slot == uploadSlot && context.Generation != upload.Generation &&
                 staleCommandsPending)
        {
            // Deliver the old command and completion after the same frame slot has a new submission.
            // Neither carries authority over the new device, even if SDL recycled a native address.
            if (renderer.TrySubmit(upload, staleCommands, out _) || renderer.Complete(uploadSlot, upload))
                throw new InvalidOperationException("Accepted work from the invalidated GPU generation.");
            staleCommands = default;
            staleCommandsPending = false;
            LateWorkRejected = true;
        }
    }

    public void BeginRecreation()
    {
        if (!LossRequested)
            throw new InvalidOperationException("Device recreation is single-attempt.");
        RecreationAttempts++;
        staleCommandsPending = true;
    }

    public void RequireRestart()
    {
        RestartRequired = true;
        staleCommands = default;
        staleCommandsPending = false;
    }

    public void RecordDevice(long generation, DesktopGpuProbe device) =>
        Devices.Add(new(generation, device.DeviceInfo!, device.Swapchain!));
}

internal sealed record UploadInjection(long Generation, int Slot, long CommandId, long FenceId, string Texture,
    int StagingBytes, int QueuedCpuUploads, int SubmittedGpuUploads, string FenceAtInjection, bool OverlapObserved)
{
    public string CommandState => "submitted";
}

internal sealed record RecoveryDevice(long Generation, GpuDeviceInfo Device, GpuSwapchainInfo Swapchain);
