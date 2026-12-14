using Unity.Cinemachine;
using UnityEngine;

// Apply the eye pose to Cinemachine's output only. The scene camera keeps its
// own follow offset, damping and lens when the player returns to third person.
[DisallowMultipleComponent]
public sealed class ParkFirstPerson : CinemachineExtension
{
    public Vector3 eye;
    public Quaternion look;
    public float fieldOfView;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if(stage!=CinemachineCore.Stage.Finalize || !enabled)return;
        state.PositionCorrection=eye-state.RawPosition;
        state.OrientationCorrection=Quaternion.Inverse(state.RawOrientation)*look;
        state.ReferenceLookAt=eye+look*Vector3.forward;
        state.Lens.FieldOfView=fieldOfView;
        state.Lens.NearClipPlane=.035f;
        state.Lens.Dutch=0;
    }
}
