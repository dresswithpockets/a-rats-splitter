using System;
using UnityEngine;

namespace WireFrameCamera;

public class WireFrameCameraComponent : MonoBehaviour
{
    private void OnPreRender()
    {
        GL.wireframe = true;
    }

    private void OnPostRender()
    {
        GL.wireframe = false;
    }
}