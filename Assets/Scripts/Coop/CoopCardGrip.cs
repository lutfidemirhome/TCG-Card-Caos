using UnityEngine;

// Coordinates for the card fan come from the same finger pads that support it.
internal sealed class CoopCardGrip
{
    readonly Transform wrist;
    readonly Transform[,] fingers = new Transform[5, 4];
    readonly Quaternion handBasis;
    readonly Quaternion[,] fingerPose = new Quaternion[5, 3];
    float posedDepth = -1f;
    Vector3 gripInHand;
    readonly float palmLength;
    public readonly bool Available;

    public CoopCardGrip(Animator rig, Transform hand)
    {
        wrist = hand;
        var first = new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightIndexProximal,
            HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightRingProximal, HumanBodyBones.RightLittleProximal };
        for (int i = 0; i < first.Length; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                fingers[i,j] = rig.GetBoneTransform((HumanBodyBones)((int)first[i] + j));
                if (!fingers[i,j]) return;
            }
            var distal = fingers[i,2];
            if (distal.childCount == 0) return;
            fingers[i,3] = distal.GetChild(0);
        }
        Vector3 along = fingers[2,0].position - wrist.position;
        Vector3 across = fingers[1,0].position - fingers[4,0].position;
        palmLength = along.magnitude;
        handBasis = Quaternion.Inverse(wrist.rotation) * Quaternion.LookRotation(Vector3.ProjectOnPlane(across, along), along);
        Available = true;
    }

    public void Hold(Quaternion body, float halfDepth, Transform grip)
    {
        Quaternion fan = body * Quaternion.Euler(-12f, -18f, -8f);
        Vector3 along = fan * new Vector3(-.82f, .572f, 0);
        Vector3 across = fan * new Vector3(.572f, .82f, 0);
        Vector3 palm = -(fan * Vector3.forward);
        wrist.rotation = Quaternion.LookRotation(across, along) * Quaternion.Inverse(handBasis);
        if (halfDepth == posedDepth)
        {
            // Locomotion writes the finger bones each frame. Reapply the cached local
            // pose while the hand follows the animated wrist through turns and reaches.
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 3; j++)
                    fingers[i,j].localRotation = fingerPose[i,j];
            grip.SetPositionAndRotation(wrist.TransformPoint(gripInHand), fan);
            return;
        }
        // Curl around the lower edge. The index and middle pads support the outward face.
        float opening = Mathf.Atan2(halfDepth, palmLength * .56f);
        for (int i = 1; i < 5; i++)
        {
            float tuck = Mathf.Max(0, i - 2);
            for (int j = 0; j < 3; j++)
            {
                float angle = (7f + j * 22f + tuck * (16f + j * 7f)) * Mathf.Deg2Rad - opening;
                Vector3 aim = along * Mathf.Cos(angle) + palm * Mathf.Sin(angle);
                Point(fingers[i,j], fingers[i,j+1], aim);
            }
        }
        var indexPad = Vector3.Lerp(fingers[1,2].position, fingers[1,3].position, .72f);
        float pad = palmLength * .065f;
        // The thumb grips nearer the wrist than the index. Wrap its first joint around
        // the bottom before laying the last phalanx against the inward face.
        var indexSurface = indexPad + palm * pad;
        var thumbPad = indexSurface - along * (.64f * palmLength) + palm * (2f * halfDepth + pad);
        var thumb = fingers[0,0]; var middle = fingers[0,1]; var distal = fingers[0,2]; var tip = fingers[0,3];
        var direction = (along * .84f - across * .50f - palm * .22f).normalized;
        var target = thumbPad - direction * (Vector3.Distance(distal.position,tip.position) * .72f);
        float a = Vector3.Distance(thumb.position, middle.position), b = Vector3.Distance(middle.position, distal.position);
        // On a thick stack the thumb contacts the face nearer its base. Keep the
        // contact on that face as we shorten the reach along the card.
        Vector3 reach = target - thumb.position;
        float normalDepth = Vector3.Dot(reach, palm);
        float span = a + b - .0002f;
        if (normalDepth > span)
        {
            direction = (direction + palm * (normalDepth - span + .003f) /
                (.72f * Vector3.Distance(distal.position, tip.position))).normalized;
            target = thumbPad - direction * (Vector3.Distance(distal.position, tip.position) * .72f);
            normalDepth = Vector3.Dot(target - thumb.position, palm);
        }
        float planarReach = Mathf.Sqrt(Mathf.Max(0, span*span - normalDepth*normalDepth));
        target = thumb.position + palm * normalDepth +
            Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target - thumb.position, palm), planarReach);
        Vector3 line = (target - thumb.position).normalized;
        float distance = Mathf.Clamp(Vector3.Distance(target, thumb.position), Mathf.Abs(a-b) + .0001f, a+b-.0001f);
        float axis = (a*a + distance*distance - b*b) / (2f*distance);
        Vector3 pole = Vector3.ProjectOnPlane(across + palm * .8f, line).normalized;
        Point(thumb, middle, line * axis + pole * Mathf.Sqrt(Mathf.Max(0f, a*a - axis*axis)));
        Point(middle, distal, target - middle.position);
        Point(distal, tip, direction);
        Vector3 actualThumb = Vector3.Lerp(distal.position, tip.position, .72f);
        Vector3 betweenPads = Vector3.ProjectOnPlane(actualThumb - indexPad, palm) * .66f;
        grip.SetPositionAndRotation(indexSurface + betweenPads + palm * halfDepth, fan);
        gripInHand = wrist.InverseTransformPoint(grip.position);
        posedDepth = halfDepth;
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 3; j++)
                fingerPose[i,j] = fingers[i,j].localRotation;
    }

    static void Point(Transform from, Transform to, Vector3 direction)
    {
        from.rotation = Quaternion.FromToRotation(to.position - from.position, direction) * from.rotation;
    }
}
