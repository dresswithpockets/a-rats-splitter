using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace WireFrameCamera
{
    [BepInPlugin("org.dresseswithpockets.", "WireFrameCamera", PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        private bool _enable = false;
        private List<GameObject> _wireFrames = new();
        
        private void Awake()
        {
            // Plugin startup logic
            Logger.LogInfo($"Plugin WireFrameCamera is loaded!");
        }

        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.F8))
                return;
            
            _enable = !_enable;
            
            var mouseLook = FindObjectOfType<MouseLook>();
            mouseLook.mouseInputDisabled = _enable;
                
            var camera = mouseLook.camera.GetComponent<Camera>();
            camera.orthographic = _enable;
            camera.orthographicSize = 62;

            var follow = mouseLook.camera.GetComponent<FollowThis>();
            follow.enabled = !_enable;

            if (_enable)
            {
                camera.transform.position += new Vector3(0f, 15f, 0f);
                camera.transform.eulerAngles = new Vector3(90f, 0f, 0f);
            }
        }

        private void OnGUI()
        {
            if (!GUI.Button(new Rect(10, 10, 200, 30), $"Toggle BirdView ({_enable})")) return;

            
            
            // todo: iterate through all box colliders and add a wireframe box primitive
            
            /*if (_enable)
            {
                foreach (var wf in _wireFrames)
                    Destroy(wf);
                _wireFrames.Clear();
                _enable = false;
            }
            else
            {
                foreach (var boxCollider in FindObjectsOfType<BoxCollider>())
                {
                    if (!boxCollider.isTrigger)
                        continue;

                    var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    primitive.name = "WireFrame";
                    _wireFrames.Add(primitive);
                    DestroyImmediate(primitive.GetComponent<BoxCollider>());
                    primitive.transform.parent = boxCollider.gameObject.transform;
                    primitive.transform.localPosition = boxCollider.center;
                    primitive.transform.localRotation = Quaternion.identity;
                    primitive.transform.localScale = boxCollider.size;

                    var meshRenderer = primitive.GetComponent<MeshRenderer>();
                    var shader = Shader.Find("Universal Render Pipeline/Unlit");
                    var surfaceIndex = shader.FindPropertyIndex("_Surface");
                    var blendIndex = shader.FindPropertyIndex("_Blend");
                    var material = new Material(shader)
                    {
                        color = new Color(0.5f,0.2f,0.2f, 0.15f),
                    };
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.SetFloat("_Surface", 1); // Transparent
                    material.SetFloat("_Blend", 1); // Premultiply
                    meshRenderer.material = material;
                }
                foreach (var camera in FindObjectsOfType<Camera>())
                    camera.gameObject.AddComponent<WireFrameCameraComponent>();
                _enable = true;
            }*/
        }
    }
}