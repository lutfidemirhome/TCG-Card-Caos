using System;
using UnityEngine;

// Each item loads independently. A client only needs the pieces currently on screen.
public sealed class CoopWardrobePart : ScriptableObject
{
    [Serializable] public struct Attachment { public GameObject prefab; public HumanBodyBones targetBone; }
    [Serializable] public struct BodySection { public int region; public Mesh mesh; public Material surface; }
    public long hiddenRegions;
    public int includedScarf;
    public SkinnedMeshRenderer[] meshes;
    public Attachment[] objects;
    public BodySection[] body;
}

