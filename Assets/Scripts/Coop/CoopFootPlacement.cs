using UnityEngine;

// Changes only the visual pose. Navigation, network positions and the first-person player remain independent.
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class CoopFootPlacement : MonoBehaviour
{
    struct SolePoint
    {
        public Transform bone;
        public Vector3 local;
    }

    struct Foot
    {
        public Transform thigh, ankle, toe;
        public SolePoint[] sole;
        public Vector3[] offsets;
        public float legLength, bottom, toeReach;
        public Vector3 toeAxis;
        public Vector3 target, contact, landingShift;
        public Quaternion rotation, ankleFromGoal, flatAnkle, toeFromAnkle;
        public Vector3[] flatSole;
        public float supportHeight, previousForward, contactWeight;
        public bool sampled, planted, calibrated;
    }

    Animator rig;
    ShopDogArea shop;
    Foot left, right;
    Vector3 lastRoot, heading, uphill;
    float lastSampleTime, floorHeight, stairBlend, pelvisOffset;
    bool hasFloor, stepping, steppingDown, leftSupports;
    float nextLookAhead, approachGrade, stepDistance, stepTravel;
    Vector3 swingFrom, swingTo, plannedHeading;

    // Match the walk clip to one or two 22 cm treads per change of support.
    const float StairStride = .255f;
    const float TreadDepth = .22f;
    float stride = TreadDepth, stepSpeed;
    public float StepLengthScale => Mathf.Lerp(1f, StairStride * (stepping ? stride / TreadDepth : 1f), stairBlend);
    public bool FeetReleased { get; private set; }

    void Awake()
    {
        rig = GetComponent<Animator>();
        left = Measure(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.LeftToes, rig.leftFeetBottomHeight);
        right = Measure(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            HumanBodyBones.RightToes, rig.rightFeetBottomHeight);
        MeasureShoes();
        CaptureFlatSole(ref left);
        CaptureFlatSole(ref right);
        shop = FindAnyObjectByType<ShopDogArea>();
    }

    Foot Measure(HumanBodyBones thighBone, HumanBodyBones shinBone, HumanBodyBones ankleBone, HumanBodyBones toeBone, float bottom)
    {
        Transform thigh = rig.GetBoneTransform(thighBone), shin = rig.GetBoneTransform(shinBone);
        Transform ankle = rig.GetBoneTransform(ankleBone), toe = rig.GetBoneTransform(toeBone);
        // Fallback for a future outfit with no separate shoe renderer.
        var result = new Foot { thigh = thigh, ankle = ankle, toe = toe ? toe : ankle, bottom = bottom,
            legLength = Vector3.Distance(thigh.position, shin.position) + Vector3.Distance(shin.position, ankle.position),
            sole = new SolePoint[9], offsets = new Vector3[9] };
        for (int i = 0; i < 9; i++)
        {
            Vector3 point = ankle.position - Vector3.up * bottom + transform.right * ((i % 3 - 1) * .045f)
                + transform.forward * (-.065f + i / 3 * .115f);
            result.sole[i] = AttachPoint(ankle, point);
        }
        Vector3 front = Vector3.ProjectOnPlane(result.toe.position - ankle.position, Vector3.up);
        result.toeAxis = front.sqrMagnitude > .0001f ? transform.InverseTransformDirection(front.normalized) : Vector3.forward;
        result.toeReach = .23f;
        return result;
    }

    static SolePoint AttachPoint(Transform bone, Vector3 world) => new SolePoint {
        bone = bone, local = Quaternion.Inverse(bone.rotation) * (world - bone.position)
    };

    void MeasureShoes()
    {
        // Bake once at outfit creation. This also works for imported meshes without Read/Write.
        // Nine boundary points then follow the actual ankle and toe bones at runtime.
        foreach (var renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!renderer.enabled || !renderer.sharedMesh ||
                !renderer.name.StartsWith("shoe", System.StringComparison.OrdinalIgnoreCase)) continue;
            var shoe = new Mesh();
            try
            {
                renderer.BakeMesh(shoe, false);
                // BakeMesh already accounts for this imported skeleton's scale. Apply only its world pose.
                Vector3[] points = shoe.vertices;
                for (int i = 0; i < points.Length; i++) points[i] = renderer.transform.position + renderer.transform.rotation * points[i];
                MeasureSole(ref left, right.ankle.position, points);
                MeasureSole(ref right, left.ankle.position, points);
            }
            finally
            {
                if (Application.isPlaying) Destroy(shoe); else DestroyImmediate(shoe);
            }
            break;
        }
    }

    void MeasureSole(ref Foot foot, Vector3 otherAnkle, Vector3[] points)
    {
        // Index 0 is the lowest point; the other eight are extremal points of the sole outline.
        float[] best = new float[9];
        for (int i = 0; i < best.Length; i++) best[i] = float.NegativeInfinity;
        Vector3 ankle = foot.ankle.position;
        Vector3 frontAxis = transform.TransformDirection(foot.toeAxis);
        float ankleToToe = Vector3.Distance(ankle, foot.toe.position);
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = points[i], d = p - ankle;
            if (d.y > .025f || (p - otherAnkle).sqrMagnitude < d.sqrMagnitude) continue;
            bool front = Vector3.Dot(p - foot.toe.position, transform.forward) > -.018f;
            Transform bone = front ? foot.toe : foot.ankle;
            if (Vector3.Dot(p - foot.toe.position, frontAxis) > 0f)
                foot.toeReach = Mathf.Max(foot.toeReach, ankleToToe + Vector3.Distance(p, foot.toe.position));
            for (int k = 0; k < best.Length; k++)
            {
                float angle = (k - 1) * Mathf.PI * .25f;
                float score = k == 0 ? -d.y : Vector3.Dot(d, transform.forward) * Mathf.Cos(angle)
                    + Vector3.Dot(d, transform.right) * Mathf.Sin(angle) - .16f * d.y;
                if (score <= best[k]) continue;
                best[k] = score;
                foot.sole[k] = AttachPoint(bone, p);
            }
        }
    }

    void CaptureFlatSole(ref Foot foot)
    {
        foot.flatAnkle = Quaternion.Inverse(transform.rotation) * foot.ankle.rotation;
        foot.toeFromAnkle = Quaternion.Inverse(foot.ankle.rotation) * foot.toe.rotation;
        foot.flatSole = new Vector3[foot.sole.Length];
        for (int i = 0; i < foot.sole.Length; i++)
        {
            var p = foot.sole[i];
            foot.flatSole[i] = transform.InverseTransformDirection(p.bone.position + p.bone.rotation * p.local - foot.ankle.position);
        }
    }

    void LateUpdate()
    {
        if (FeetReleased || stairBlend <= .001f) return;
        SetToeRoll(left);
        SetToeRoll(right);
    }

    void SetToeRoll(Foot foot)
    {
        if (foot.toe == foot.ankle) return;
        // Humanoid ankle IK does not control the separate toe joint. During
        // support its free toe-off curve would curl a rigid sneaker off the tread.
        foot.toe.rotation = Quaternion.Slerp(foot.toe.rotation, foot.ankle.rotation * foot.toeFromAnkle,
            stairBlend * (stepping ? 1f : .88f));
    }

    void OnAnimatorIK(int layer)
    {
        if (layer != 0 || !shop || Time.deltaTime <= 0f) return;
        float dt = Time.deltaTime;
        Vector3 root = transform.position;
        Vector3 travel = root - lastRoot;
        bool reset = lastSampleTime == 0f || Time.time - lastSampleTime > .15f || travel.sqrMagnitude > .5f;
        lastSampleTime = Time.time;
        lastRoot = root;
        if (reset || FeetReleased || travel.sqrMagnitude > 1e-10f)
            hasFloor = TryGround(root, root.y, out floorHeight);

        float rise = travel.y;
        travel.y = 0f;
        float distance = travel.magnitude;
        Vector3 direction = distance > dt * .03f ? travel / distance : Vector3.zero;
        if (!left.calibrated) CalibrateGoal(ref left, AvatarIKGoal.LeftFoot);
        if (!right.calibrated) CalibrateGoal(ref right, AvatarIKGoal.RightFoot);
        bool wasReleased = FeetReleased;
        FeetReleased = IsAboveSupport(root, direction, reset ? 0f : rise / dt, wasReleased);
        if (FeetReleased || reset || wasReleased)
        {
            left.sampled = right.sampled = left.planted = right.planted = false;
            stairBlend = pelvisOffset = approachGrade = nextLookAhead = 0f;
            stepping = false;
            stepSpeed = 0f;
            heading = transform.forward;
        }
        if (!FeetReleased && direction != Vector3.zero && !reset)
        {
            heading = direction;
            stepSpeed = Mathf.Lerp(stepSpeed, distance / dt, 1f - Mathf.Exp(-dt / .075f));
            if (Time.time >= nextLookAhead)
            {
                nextLookAhead = Time.time + .09f;
                approachGrade = 0f;
                // The leading shoe reaches the first riser before the body starts to rise.
                // Keep following the rear shoe for the same distance when leaving the last tread.
                if (hasFloor && TryGround(root + heading * .60f, root.y, out float ahead) &&
                    TryGround(root - heading * .48f, root.y, out float behind))
                {
                    float difference = ahead - behind;
                    approachGrade = Mathf.InverseLerp(.09f, .24f, Mathf.Abs(difference));
                    if (approachGrade > 0f) uphill = difference > 0f ? heading : -heading;
                }
            }
            float grade = Mathf.Abs(rise) / distance;
            if ((stairBlend > 0f || grade > .12f) && TryGround(root + heading * .22f, root.y, out float front)
                && TryGround(root - heading * .22f, root.y, out float back))
            {
                grade = Mathf.Abs(front - back) / .44f;
                if (Mathf.Abs(front - back) > .08f) uphill = front > back ? heading : -heading;
            }
            float weight = Mathf.Max(approachGrade, Mathf.InverseLerp(.16f, .82f, grade));
            // Give the walking clip a full step to take over on the flat landing.
            stairBlend = Mathf.MoveTowards(stairBlend, weight, (steppingDown && weight < stairBlend ? 3.5f : 7f) * dt);
        }
        else if (!FeetReleased && steppingDown && stairBlend > 0f && hasFloor)
        {
            if (Time.time >= nextLookAhead)
            {
                nextLookAhead = Time.time + .09f;
                approachGrade = TryGround(root - heading * .48f, root.y, out float rear)
                    && TryGround(root + heading * .22f, root.y, out float front)
                    && Mathf.Abs(rear - floorHeight) < .07f && Mathf.Abs(front - floorHeight) < .07f ? 0f : 1f;
            }
            if (approachGrade <= 0f)
                stairBlend = Mathf.MoveTowards(stairBlend, 0f, 3.5f * dt);
        }

        float floorOffset = hasFloor && !FeetReleased ? Mathf.Clamp(floorHeight - root.y, -.09f, .05f) : 0f;
        if (stairBlend <= .001f || FeetReleased)
        {
            stepping = false;
            left.sampled = right.sampled = left.planted = right.planted = false;
            Release(AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee);
            Release(AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee);
            pelvisOffset = Mathf.MoveTowards(pelvisOffset, floorOffset, .55f * dt);
            rig.bodyPosition += Vector3.up * pelvisOffset;
            return;
        }

        bool l, r;
        float gradeDirection = Vector3.Dot(heading, uphill);
        if (Mathf.Abs(gradeDirection) > .60f && Vector3.Dot(heading, transform.forward) > .5f)
        {
            PlanSteps(root, distance, gradeDirection < 0f);
            l = r = true;
        }
        else
        {
            if (stepping) left.sampled = right.sampled = left.planted = right.planted = false;
            stepping = false;
            l = PlanFoot(ref left, right, AvatarIKGoal.LeftFoot, root, distance / dt);
            r = PlanFoot(ref right, left, AvatarIKGoal.RightFoot, root, distance / dt);
        }
        float stanceHeight = l && r ? Mathf.Lerp(left.supportHeight, right.supportHeight,
            right.contactWeight / (left.contactWeight + right.contactWeight)) :
            l ? left.supportHeight : r ? right.supportHeight : root.y;
        float bodyOffset = Mathf.Clamp(stanceHeight - root.y, -.12f, .16f);
        // Avoid straightening a knee to reach an unusually low tread. The main
        // body still travels smoothly between successive support transfers.
        if (l && left.planted) bodyOffset = Mathf.Min(bodyOffset, ReachCeiling(left));
        if (r && right.planted) bodyOffset = Mathf.Min(bodyOffset, ReachCeiling(right));
        pelvisOffset = Mathf.MoveTowards(pelvisOffset, Mathf.Lerp(floorOffset, Mathf.Clamp(bodyOffset, -.15f, .16f), stairBlend), .9f * dt);
        rig.bodyPosition += Vector3.up * pelvisOffset;
        Solve(left, l, AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee, -.025f);
        Solve(right, r, AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee, .025f);
    }

    void PlanSteps(Vector3 root, float distance, bool descending)
    {
        if (!stepping || descending != steppingDown || Vector3.Dot(heading, plannedHeading) < .65f)
        {
            stepping = true;
            steppingDown = descending;
            left.contact = InitialContact(left, AvatarIKGoal.LeftFoot, root);
            right.contact = InitialContact(right, AvatarIKGoal.RightFoot, root);
            leftSupports = Vector3.Dot(left.contact - right.contact, heading) >= 0f;
            BeginStep(root);
        }
        else if (stepTravel >= stepDistance && distance > Time.deltaTime * .03f)
        {
            if (leftSupports) right.contact = swingTo; else left.contact = swingTo;
            leftSupports = !leftSupports;
            BeginStep(root);
        }
        // Finish a suspended step if a peer stops in the middle of the staircase.
        stepTravel = Mathf.Min(stepDistance, stepTravel + (distance > Time.deltaTime * .03f ? distance : Time.deltaTime * .36f));
        float phase = stepTravel / stepDistance;
        if (leftSupports)
        {
            Plant(ref left);
            Swing(ref right, phase);
        }
        else
        {
            Plant(ref right);
            Swing(ref left, phase);
        }
    }

    Vector3 InitialContact(Foot foot, AvatarIKGoal goal, Vector3 root)
    {
        Vector3 ankle = rig.GetIKPosition(goal);
        ankle -= heading * (Vector3.Dot(ankle - root, heading) * (1f - StairStride));
        if (FlatSupport(foot, ankle, root.y, out float support)) ankle.y = support;
        return ankle;
    }

    void BeginStep(Vector3 root)
    {
        Foot moving = leftSupports ? right : left;
        Foot supporting = leftSupports ? left : right;
        plannedHeading = heading;
        swingFrom = moving.contact;
        float lane = Vector3.Dot(moving.thigh.position - root, transform.right);
        // A peer at full walking speed covers two narrow treads in a step.
        // Choose the stride only at weight transfer, keeping the planted shoe fixed between samples.
        stride = steppingDown ? Mathf.Lerp(TreadDepth, 2f * TreadDepth, Mathf.InverseLerp(1f, 2.7f, stepSpeed)) : TreadDepth;
        Vector3 nominal = root + heading * (stride + .10f) + transform.right * lane;
        // Search once per step for the next reachable tread, with room for the ball of the foot.
        // The supporting leg will stay at this exact world position for the entire next step.
        swingTo = nominal;
        float best = float.PositiveInfinity;
        for (int i = -7; i <= 7; i++)
        {
            Vector3 candidate = nominal + heading * (i * .022f);
            float run = Vector3.Dot(candidate - supporting.contact, heading);
            if (run < .105f || run > stride + .15f || !FlatSupport(moving, candidate, root.y, out float y)) continue;
            Vector3 toeAxis = transform.TransformDirection(moving.toeAxis);
            if (!StepGround(candidate + toeAxis * .11f, root.y, out float ball)) continue;
            // A rigid sole can overhang the open side. Its outer front corner must not extend
            // under the next, higher nosing when the shoe rolls into the loaded pose.
            float intrusion = StepGround(candidate + toeAxis * moving.toeReach + uphill * .015f, root.y, out float nose)
                ? Mathf.Max(0f, nose - ball - .08f) : 0f;
            float rise = (y - supporting.contact.y) * (steppingDown ? -1f : 1f);
            if (rise < -.12f || rise > stride * (.245f / TreadDepth) + .15f) continue;
            float cost = Mathf.Abs(run - stride) + .6f * Mathf.Abs(Vector3.Dot(candidate - nominal, heading))
                + .85f * Mathf.Abs(rise - stride * (.245f / TreadDepth)) + 2.8f * Mathf.Max(0f, y - moving.bottom - ball - .075f) + 12f * intrusion;
            if (cost >= best) continue;
            best = cost;
            candidate.y = y;
            swingTo = candidate;
        }
        if (float.IsPositiveInfinity(best))
        {
            swingTo = nominal;
            if (FlatSupport(moving, swingTo, root.y, out float y)) swingTo.y = y;
        }
        stepDistance = Mathf.Clamp(Vector3.Dot(swingTo - root, heading) - .10f, stride - .09f, stride + .10f);
        stepTravel = 0f;
    }

    bool FlatSupport(Foot foot, Vector3 ankle, float rootY, out float required)
    {
        required = float.NegativeInfinity;
        for (int i = 0; i < foot.flatSole.Length; i++)
        {
            Vector3 offset = transform.TransformDirection(foot.flatSole[i]);
            if (StepGround(ankle + offset + uphill * .012f, rootY, out float y))
                required = Mathf.Max(required, y - offset.y + .009f);
        }
        return !float.IsNegativeInfinity(required);
    }

    void Plant(ref Foot foot)
    {
        foot.planted = true;
        foot.contactWeight = 1f;
        foot.target = foot.contact;
        foot.supportHeight = foot.target.y - foot.bottom;
        foot.rotation = transform.rotation * foot.flatAnkle * Quaternion.Inverse(foot.ankleFromGoal);
    }

    void Swing(ref Foot foot, float phase)
    {
        // In descent the heel must clear the upper edge before weight moves onto the lower tread.
        float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(steppingDown ? 0f : .20f, .97f, phase));
        float lift = Mathf.SmoothStep(0f, 1f, steppingDown ? Mathf.InverseLerp(.16f, 1f, phase) : Mathf.Clamp01(phase / .73f));
        if (steppingDown)
            lift = Mathf.Lerp(lift, phase, Mathf.InverseLerp(TreadDepth, 2f * TreadDepth, stride) * .8f);
        float arc = Mathf.Sin(Mathf.PI * phase);
        foot.target = Vector3.Lerp(swingFrom, swingTo, travel);
        foot.target.y = Mathf.Lerp(swingFrom.y, swingTo.y, lift) + (steppingDown ? .04f : .066f) * arc;
        foot.planted = phase >= .95f;
        foot.contactWeight = Mathf.Lerp(.18f, 1f, Mathf.InverseLerp(.7f, 1f, phase));
        foot.supportHeight = Mathf.Lerp(swingFrom.y, swingTo.y, phase) - foot.bottom;
        var flat = transform.rotation * foot.flatAnkle * Quaternion.Inverse(foot.ankleFromGoal);
        // A small toe lift accompanies the climb. Yaw and roll remain those of the character's shoe.
        foot.rotation = Quaternion.AngleAxis((steppingDown ? 5f : -7f) * arc, transform.right) * flat;
    }

    bool IsAboveSupport(Vector3 root, Vector3 direction, float verticalSpeed, bool wasReleased)
    {
        float clearance = hasFloor ? root.y - floorHeight : float.PositiveInfinity;
        // The capsule and its skin extend behind its centre. On the shop's open stairs the
        // centre can be over the lower tread (or a gap) while the rear still bears the load.
        Vector3 along = direction != Vector3.zero ? direction : heading;
        if (clearance > .10f && verticalSpeed <= .6f && along != Vector3.zero &&
            TryGround(root - along * .30f, root.y, out float rear) && root.y - rear <= .23f && rear - root.y < .25f &&
            (hasFloor ? rear - floorHeight > .08f :
                TryGround(root + along * .13f, root.y, out float front) && rear - front > .08f))
            return false;
        if (!hasFloor) return true;
        if (wasReleased) return clearance > .10f || verticalSpeed > .6f;
        if (clearance > .36f) return true;
        if (clearance < .10f || verticalSpeed < 2f) return false;
        return direction == Vector3.zero || !TryGround(root + direction * .28f, root.y, out float ahead)
            || ahead < floorHeight + .075f;
    }

    void CalibrateGoal(ref Foot foot, AvatarIKGoal goal)
    {
        foot.ankleFromGoal = Quaternion.Inverse(rig.GetIKRotation(goal)) * foot.ankle.rotation;
        foot.calibrated = true;
    }

    bool PlanFoot(ref Foot foot, Foot other, AvatarIKGoal goal, Vector3 root, float speed)
    {
        Vector3 animated = rig.GetIKPosition(goal);
        foot.rotation = rig.GetIKRotation(goal);
        float forward = Vector3.Dot(animated - root, heading);
        bool continuing = foot.sampled;
        float swingSpeed = continuing ? (forward - foot.previousForward) / Time.deltaTime : 0f;
        foot.previousForward = forward;
        foot.sampled = true;
        float lift = Mathf.Clamp(animated.y - root.y - foot.bottom, 0f, .25f);
        float swing = Mathf.InverseLerp(.04f, .7f, swingSpeed);
        Vector3 ankle = animated - heading * (forward * (1f - StairStride));
        if (other.planted && other.sampled)
        {
            // On this steep run a leading leg cannot reach two treads below a
            // loaded trailing leg. Delay the remainder of its swing until weight transfers.
            float extra = Vector3.Dot(ankle - other.contact, heading) - .22f;
            if (extra > 0f) ankle -= heading * extra;
        }

        Quaternion pose = foot.rotation * foot.ankleFromGoal * Quaternion.Inverse(foot.ankle.rotation);
        Vector3 toeDirection = pose * (foot.toe.position - foot.ankle.position);
        float pitch = Mathf.Atan2(-toeDirection.y, Vector3.Dot(toeDirection, transform.forward)) * Mathf.Rad2Deg;
        // The ankle-to-toe bone slopes about 30 degrees in a flat sneaker. Permit a
        // further 32 degrees of toe-off, without letting a vertical heel sweep into the tread behind.
        if (pitch > 62f)
        {
            Quaternion unroll = Quaternion.AngleAxis(62f - pitch, transform.right);
            foot.rotation = unroll * foot.rotation;
            pose = unroll * pose;
        }
        for (int i = 0; i < foot.sole.Length; i++)
        {
            var p = foot.sole[i];
            Quaternion roll = p.bone == foot.toe ? Quaternion.Slerp(p.bone.rotation,
                foot.ankle.rotation * foot.toeFromAnkle, stairBlend * .88f) : p.bone.rotation;
            foot.offsets[i] = pose * (p.bone.position + roll * p.local - foot.ankle.position);
        }
        bool stance = speed < .06f || (swingSpeed < .05f && lift < .13f);
        if (stance && !foot.planted)
        {
            foot.contact = FitOnTread(foot, ankle, root.y);
            foot.landingShift = foot.contact - ankle;
        }
        foot.planted = stance;
        if (stance)
        {
            Vector3 drift = Vector3.ProjectOnPlane(foot.contact - ankle, Vector3.up);
            // A turn or network correction starts a new contact instead of stretching the leg.
            if ((drift - foot.landingShift).sqrMagnitude > .11f * .11f)
            {
                foot.contact = FitOnTread(foot, ankle, root.y);
                foot.landingShift = foot.contact - ankle;
            }
            ankle.x = foot.contact.x;
            ankle.z = foot.contact.z;
        }

        float required = float.NegativeInfinity, leadingDistance = float.NegativeInfinity;
        Vector3 leading = Vector3.zero;
        for (int i = 0; i < foot.offsets.Length; i++)
        {
            Vector3 offset = foot.offsets[i];
            if (TryGround(ankle + offset + uphill * .012f, root.y, out float tread))
                required = Mathf.Max(required, tread - offset.y);
            float along = Vector3.Dot(offset, heading);
            if (along > leadingDistance) { leadingDistance = along; leading = offset; }
        }
        if (float.IsNegativeInfinity(required))
        {
            foot.sampled = foot.planted = false;
            return false;
        }

        // Lift before the shoe reaches the riser. On descent the heel stays above
        // the previous tread until it has passed its edge, then lowers continuously.
        if (swing > 0f)
        {
            if (TryGround(ankle + leading + heading * .11f, root.y, out float next))
                required += Mathf.Clamp(next - leading.y - required, 0f, .27f) * .72f * swing;
        }
        float swingClearance = swing * (.035f + lift * .70f);
        float height = required + .008f + swingClearance;
        if (continuing) height = Mathf.Max(height, foot.target.y - 2.4f * Time.deltaTime);
        ankle.y = height;
        foot.target = ankle;
        foot.supportHeight = required - foot.bottom;
        foot.contactWeight = stance ? 1f : .20f;
        return true;
    }

    Vector3 FitOnTread(Foot foot, Vector3 ankle, float rootY)
    {
        if (uphill.sqrMagnitude < .5f || !TryGround(ankle, rootY, out float intended)) return ankle;
        Vector3 leading = foot.offsets[0];
        for (int i = 1; i < foot.offsets.Length; i++)
            if (Vector3.Dot(foot.offsets[i] - leading, uphill) > 0f) leading = foot.offsets[i];
        // When the front lip of the shoe overlaps the next riser, bring it back
        // onto the same tread. The downhill edge can safely overhang the open side.
        if (Vector3.Dot(uphill, transform.forward) < -.5f)
        {
            // A planted downhill shoe rolls toward its toes before lift-off. Its
            // rounded heel then projects farther uphill than it did at touchdown.
            float heelRoom = .162f - Vector3.Dot(leading, uphill);
            if (heelRoom > 0f) leading += uphill * heelRoom;
        }
        for (int i = 0; i <= 8; i++)
        {
            Vector3 fitted = ankle - uphill * (.022f * i);
            if (TryGround(fitted + leading + uphill * .018f, rootY, out float outer) && outer <= intended + .065f)
                return fitted;
        }
        return ankle;
    }

    static float ReachCeiling(Foot foot)
    {
        Vector3 to = foot.target - foot.thigh.position;
        float radius = foot.legLength * .97f;
        float horizontal = to.x * to.x + to.z * to.z;
        return to.y + Mathf.Sqrt(Mathf.Max(.01f, radius * radius - horizontal));
    }

    void Solve(Foot foot, bool supported, AvatarIKGoal goal, AvatarIKHint hint, float side)
    {
        if (!supported) { Release(goal, hint); return; }
        Vector3 hip = foot.thigh.position + Vector3.up * pelvisOffset;
        Vector3 target = hip + Vector3.ClampMagnitude(foot.target - hip, foot.legLength * .985f);
        // The humanoid hint specifies a bend plane, not a desired knee joint location.
        // Bias it in front of the body, on its original side, to keep flexion anatomical.
        Vector3 knee = (hip + target) * .5f + transform.forward * (foot.legLength * .55f) + transform.right * side;
        rig.SetIKHintPosition(hint, knee);
        rig.SetIKHintPositionWeight(hint, stairBlend);
        rig.SetIKPosition(goal, target);
        rig.SetIKPositionWeight(goal, stairBlend);
        // Keep the walking clip's heel strike and toe-off as the knee changes flexion.
        rig.SetIKRotation(goal, foot.rotation);
        rig.SetIKRotationWeight(goal, stairBlend);
    }

    void Release(AvatarIKGoal goal, AvatarIKHint hint)
    {
        rig.SetIKPositionWeight(goal, 0f);
        rig.SetIKRotationWeight(goal, 0f);
        rig.SetIKHintPositionWeight(hint, 0f);
    }

    bool TryGround(Vector3 point, float rootY, out float height)
        => shop.TryFootHeight(point, rootY, out height);

    // The body can still be on the upper tread when planning two treads ahead.
    // Extend only the footfall probe. Grounding and airborne detection use the normal range.
    bool StepGround(Vector3 point, float rootY, out float height)
        => shop.TryFootHeight(point, rootY, out height, steppingDown ? .85f : 0f);
}
