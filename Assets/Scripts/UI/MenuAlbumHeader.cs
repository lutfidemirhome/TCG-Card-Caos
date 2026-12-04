using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class MenuAlbumHeader : BaseMeshEffect
{
    public override void ModifyMesh(VertexHelper mesh)
    {
        var image = (Image)graphic;
        var sprite = image.overrideSprite;
        if (!IsActive() || !sprite || image.type != Image.Type.Sliced)
            return;

        var inner = DataUtility.GetInnerUV(sprite);
        var outer = DataUtility.GetOuterUV(sprite);
        UIVertex bottom = default, top = default;
        for (int i = 0; i + 3 < mesh.currentVertCount; i += 4)
        {
            mesh.PopulateUIVertex(ref bottom, i);
            mesh.PopulateUIVertex(ref top, i + 2);
            if (!Mathf.Approximately(bottom.uv0.x, inner.x) || !Mathf.Approximately(bottom.uv0.y, inner.w)
                || !Mathf.Approximately(top.uv0.x, inner.z) || !Mathf.Approximately(top.uv0.y, outer.w))
                continue;

            float sliceHeight = (top.uv0.y - bottom.uv0.y) * sprite.texture.height;
            float width = top.position.x - bottom.position.x;
            if (sliceHeight <= 0 || width <= 0) return;
            float naturalWidth = (top.uv0.x - bottom.uv0.x) * sprite.texture.width
                                 * (top.position.y - bottom.position.y) / sliceHeight;

            // Only the straight rails between the curved shoulders and title plate may stretch.
            const float shoulder = .09f, plateStart = .14f;
            float scale = Mathf.Min(width, naturalWidth);
            float railStart = shoulder * scale;
            float railEnd = (width - (1f - 2f * plateStart) * scale) * .5f;
            WriteStrip(mesh, bottom, top, 0, railStart, 0, shoulder, i);
            WriteStrip(mesh, bottom, top, railStart, railEnd, shoulder, plateStart);
            WriteStrip(mesh, bottom, top, railEnd, width - railEnd, plateStart, 1f - plateStart);
            WriteStrip(mesh, bottom, top, width - railEnd, width - railStart, 1f - plateStart, 1f - shoulder);
            WriteStrip(mesh, bottom, top, width - railStart, width, 1f - shoulder, 1f);
            return;
        }
    }

    static void WriteStrip(VertexHelper mesh, UIVertex bottom, UIVertex top, float left, float right,
        float u0, float u1, int existing = -1)
    {
        float x = bottom.position.x;
        float uLeft = Mathf.Lerp(bottom.uv0.x, top.uv0.x, u0);
        float uRight = Mathf.Lerp(bottom.uv0.x, top.uv0.x, u1);
        var bl = bottom;
        var tl = top;
        bl.position.x = tl.position.x = x + left;
        bl.uv0.x = tl.uv0.x = uLeft;
        bottom.position.x = top.position.x = x + right;
        bottom.uv0.x = top.uv0.x = uRight;
        if (existing >= 0)
        {
            mesh.SetUIVertex(bl, existing);
            mesh.SetUIVertex(tl, existing + 1);
            mesh.SetUIVertex(top, existing + 2);
            mesh.SetUIVertex(bottom, existing + 3);
            return;
        }

        int start = mesh.currentVertCount;
        mesh.AddVert(bl);
        mesh.AddVert(tl);
        mesh.AddVert(top);
        mesh.AddVert(bottom);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 2, start + 3, start);
    }
}
