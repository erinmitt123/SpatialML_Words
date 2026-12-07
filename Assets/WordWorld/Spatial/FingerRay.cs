using ByteDance.PICO.SpatialAdapter.Component;
using ByteDance.PICO.XR;
using UnityEngine;
using UnityEngine.EventSystems;
#if UNITY_ANDROID && !UNITY_EDITOR && PICO_MS_SDK
using ByteDance.PICO.Spatial.Stage;
#endif

namespace WordWorld.Spatial
{
    /// <summary>
    /// A ray from each tracked index fingertip, always shown while the hand is tracked (Nov 16
    /// review: "there should be a ray coming from my finger at all times to tap on it"). In spatial
    /// mode the system targets with eye gaze and draws no hand ray, so the app draws its own: it
    /// follows the hand's aim pose, lights up whatever it points at (the same hover a gaze or
    /// controller gives) and taps it on an index pinch. Poke and gaze-pinch keep working; ClickGate
    /// stops one pinch counting twice and keeps a gaze-pinch from tapping something the ray is not on.
    ///
    /// Hand data comes from the spatial runtime (StagePlatform). The PXR_Plugin hand calls this used
    /// at first live in PxrPlatform, which a spatial app never loads: on Swan every call threw
    /// DllNotFoundException, every frame, and no ray was ever drawn (Nov 24 log).
    /// </summary>
    [AddComponentMenu("Word World/Finger Ray")]
    public sealed class FingerRay : MonoBehaviour
    {
        [Tooltip("Beam plate per hand, left then right (native text background).")]
        [SerializeField] private SpatialAdapterNativeText[] m_beams = new SpatialAdapterNativeText[2];
        [Tooltip("Dot plate per hand where the ray lands.")]
        [SerializeField] private SpatialAdapterNativeText[] m_dots = new SpatialAdapterNativeText[2];
        [SerializeField] private float m_beamWidth = 0.0035f;
        [Tooltip("Length when the ray points at nothing.")]
        [SerializeField] private float m_idleLength = 0.6f;
        [SerializeField] private float m_maxDistance = 4f;
        [SerializeField] private Color m_idleColor = new Color(1f, 1f, 1f, 0.55f);
        [SerializeField] private Color m_targetColor = new Color32(0x1E, 0x6E, 0x58, 0xE6);

        private readonly HandState[] m_hands = { new HandState(HandType.HandLeft), new HandState(HandType.HandRight) };
        private readonly RaycastHit[] m_hits = new RaycastHit[16];
        private bool m_loggedState;
        private float m_firstTry = -1f;

        /// <summary>Clickable objects a ray is on right now (null when none).</summary>
        public static GameObject LeftTarget { get; private set; }
        public static GameObject RightTarget { get; private set; }

        /// <summary>True when any ray is pointing at something clickable.</summary>
        public static bool AnyTarget => LeftTarget != null || RightTarget != null;

        public static bool IsTarget(GameObject go) => go != null && (go == LeftTarget || go == RightTarget);

        private const int LeftPointerId = -51;
        private const int RightPointerId = -52;

        public static bool IsRayPointer(int pointerId) => pointerId == LeftPointerId || pointerId == RightPointerId;

        private sealed class HandState
        {
            public readonly HandType Hand;
            public GameObject Target;
            public bool Pinching;
            public PointerEventData Pointer;
            // Smoothed aim, so the ray does not shake with every tremor of the hand.
            public Vector3 Direction;
            public bool HasDirection;
#if UNITY_ANDROID && !UNITY_EDITOR && PICO_MS_SDK
            public HandJointResult Joints = new HandJointResult { jointLocations = new Pose[26] };
            public HandPinchState Pinch;
#endif

            public HandState(HandType hand) => Hand = hand;
        }

        // Pinch with hysteresis: a pinch starts above PinchOn and ends below PinchOff, so a hand
        // resting half-closed does not tap over and over.
        private const float PinchOn = 0.85f;
        private const float PinchOff = 0.5f;
        // The ray points from an estimated shoulder through the index knuckle, as system hand rays
        // do: far steadier than the fingertip's own direction, which swings with every finger move.
        private const float ShoulderDrop = 0.15f;
        private const float ShoulderWidth = 0.14f;
        private const float AimSmoothing = 18f;

        private bool m_started;
        private bool m_unavailable;
        private bool m_loggedHand;

        private void Update()
        {
            if (m_firstTry < 0f) m_firstTry = Time.unscaledTime;
            for (int i = 0; i < m_hands.Length; i++) UpdateHand(i, m_hands[i]);
            LeftTarget = m_hands[0].Target;
            RightTarget = m_hands[1].Target;
        }

        private void OnDisable()
        {
            for (int i = 0; i < m_hands.Length; i++)
            {
                SetTarget(m_hands[i], null);
                Show(i, false);
            }
            LeftTarget = RightTarget = null;
        }

        private void UpdateHand(int index, HandState hand)
        {
            bool tracked = ReadHand(hand, out Vector3 tip, out Vector3 knuckle, out float pinch);
            // One line once a session: tells "no hand data in spatial mode" apart from "hidden".
            if (!m_loggedState && (tracked || Time.unscaledTime - m_firstTry > 15f))
            {
                m_loggedState = true;
                Debug.Log($"[WordWorld.FingerRay] hand joints {(tracked ? "available" : "not available")} ({hand.Hand})");
            }
            if (!tracked || !HeadPose.TryGet(out Pose head))
            {
                SetTarget(hand, null);
                hand.Pinching = false;
                hand.HasDirection = false;
                Show(index, false);
                return;
            }
            if (!m_loggedHand)
            {
                // Confirms the joints share the head's space: a fingertip should be 0.2-0.8 m away.
                m_loggedHand = true;
                Debug.Log($"[WordWorld.FingerRay] {hand.Hand} fingertip {tip} is {Vector3.Distance(tip, head.position):F2} m from the head {head.position}");
            }

            Vector3 right = Vector3.ProjectOnPlane(head.rotation * Vector3.right, Vector3.up).normalized;
            Vector3 shoulder = head.position + Vector3.down * ShoulderDrop +
                right * (hand.Hand == HandType.HandLeft ? -ShoulderWidth : ShoulderWidth);
            Vector3 aim = knuckle - shoulder;
            if (aim.sqrMagnitude < 1e-4f) aim = head.rotation * Vector3.forward;
            aim.Normalize();
            hand.Direction = hand.HasDirection
                ? Vector3.Slerp(hand.Direction, aim, 1f - Mathf.Exp(-AimSmoothing * Time.unscaledDeltaTime))
                : aim;
            hand.HasDirection = true;
            Vector3 direction = hand.Direction;
            Vector3 origin = tip;

            GameObject target = Cast(origin, direction, out float distance);
            SetTarget(hand, target, origin, direction, distance);

            bool pinching = hand.Pinching ? pinch > PinchOff : pinch > PinchOn;
            if (pinching && !hand.Pinching && target != null) Click(hand, target, origin + direction * distance);
            hand.Pinching = pinching;

            Draw(index, head, origin, direction, target != null ? distance : m_idleLength, target != null);
        }

        // Index fingertip and knuckle, and how pinched the hand is (0 open .. 1 pinched).
        private bool ReadHand(HandState hand, out Vector3 tip, out Vector3 knuckle, out float pinch)
        {
            tip = knuckle = default;
            pinch = 0f;
            if (m_unavailable) return false;
#if UNITY_ANDROID && !UNITY_EDITOR && PICO_MS_SDK
            try
            {
                if (!m_started)
                {
                    m_started = true;
                    bool started = SpatialNativeApi.Pmp_StartHandTracking();
                    Debug.Log($"[WordWorld.FingerRay] spatial hand tracking start {started}, supported {SpatialNativeApi.Pmp_GetHandTrackingSupported()}, state {SpatialNativeApi.Pmp_GetHandTrackingState()}");
                }
                SpatialNativeApi.Pmp_GetHandHandJointResult((int)hand.Hand, ref hand.Joints);
                Pose[] joints = hand.Joints.jointLocations;
                if (hand.Joints.isActive != 1 || joints == null || joints.Length <= (int)HandJoint.JointIndexTip) return false;
                tip = joints[(int)HandJoint.JointIndexTip].position;
                knuckle = joints[(int)HandJoint.JointIndexProximal].position;
                // Thumb to index distance: 3.5 cm apart reads as open, 1.5 cm as pinched. The
                // runtime's own pinch strength is used too when it reports one.
                float gap = Vector3.Distance(tip, joints[(int)HandJoint.JointThumbTip].position);
                pinch = Mathf.Clamp01((0.035f - gap) / 0.02f);
                SpatialNativeApi.Pmp_GetHandTrackerPinchState((int)hand.Hand, ref hand.Pinch);
                if (hand.Pinch.isActive == 1) pinch = Mathf.Max(pinch, hand.Pinch.pinchStrengthIndex);
                return true;
            }
            catch (System.Exception e)
            {
                // Never throw every frame: report once and stop asking.
                m_unavailable = true;
                Debug.LogWarning($"[WordWorld.FingerRay] spatial hand tracking unavailable, no finger ray: {e.GetType().Name}: {e.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        // The nearest thing a pointer could tap. Room mesh and the rays' own plates are skipped.
        private GameObject Cast(Vector3 origin, Vector3 direction, out float distance)
        {
            distance = m_idleLength;
            int count = Physics.RaycastNonAlloc(origin, direction, m_hits, m_maxDistance, ~0, QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            GameObject found = null;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = m_hits[i];
                if (hit.distance >= best || hit.collider.transform.IsChildOf(transform)) continue;
                GameObject handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.collider.gameObject);
                if (handler == null) continue;
                best = hit.distance;
                found = handler;
            }
            if (found != null) distance = best;
            return found;
        }

        private void SetTarget(HandState hand, GameObject target, Vector3 origin = default, Vector3 direction = default, float distance = 0f)
        {
            if (hand.Target == target) return;
            PointerEventData data = Pointer(hand, origin + direction * distance);
            if (hand.Target != null) ExecuteEvents.Execute(hand.Target, data, ExecuteEvents.pointerExitHandler);
            hand.Target = target;
            if (target != null) ExecuteEvents.Execute(target, data, ExecuteEvents.pointerEnterHandler);
        }

        private void Click(HandState hand, GameObject target, Vector3 point)
        {
            if (!ClickGate.Allow(target, fromRay: true)) return;
            Debug.Log($"[WordWorld.FingerRay] {hand.Hand} pinch on {target.name}");
            ExecuteEvents.Execute(target, Pointer(hand, point), ExecuteEvents.pointerClickHandler);
        }

        private PointerEventData Pointer(HandState hand, Vector3 point)
        {
            hand.Pointer ??= new PointerEventData(EventSystem.current) { pointerId = hand.Hand == HandType.HandLeft ? LeftPointerId : RightPointerId };
            hand.Pointer.pointerCurrentRaycast = new RaycastResult { gameObject = hand.Target, worldPosition = point };
            return hand.Pointer;
        }

        // The beam is a thin plate along the ray, turned about its own axis to face the eyes.
        private void Draw(int index, Pose head, Vector3 origin, Vector3 direction, float length, bool onTarget)
        {
            SpatialAdapterNativeText beam = index < m_beams.Length ? m_beams[index] : null;
            SpatialAdapterNativeText dot = index < m_dots.Length ? m_dots[index] : null;
            Color color = onTarget ? m_targetColor : m_idleColor;
            if (beam != null)
            {
                Vector3 middle = origin + direction * (length * 0.5f);
                Vector3 toEye = Vector3.ProjectOnPlane(middle - head.position, direction);
                if (toEye.sqrMagnitude < 1e-6f) toEye = Vector3.ProjectOnPlane(head.rotation * Vector3.forward, direction);
                beam.transform.SetPositionAndRotation(middle, Quaternion.LookRotation(toEye, direction));
                beam.BackgroundSize = new Vector2(m_beamWidth, length);
                beam.BackgroundColor = color;
                if (!beam.gameObject.activeSelf) beam.gameObject.SetActive(true);
            }
            if (dot != null)
            {
                Vector3 end = origin + direction * length;
                dot.transform.SetPositionAndRotation(end - direction * 0.004f, Quaternion.LookRotation(end - head.position));
                dot.BackgroundColor = color;
                // Always shown, like a system hand ray's cursor: it shows where a pinch would land.
                if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
            }
        }

        private void Show(int index, bool visible)
        {
            if (index < m_beams.Length && m_beams[index] != null && m_beams[index].gameObject.activeSelf != visible)
                m_beams[index].gameObject.SetActive(visible);
            if (!visible && index < m_dots.Length && m_dots[index] != null && m_dots[index].gameObject.activeSelf)
                m_dots[index].gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// One tap per pinch, whichever path delivers it first: the system's gaze-pinch or poke, or a
    /// finger ray. While a ray is on something, a system tap elsewhere is ignored, so what the ray
    /// shows is what gets tapped.
    /// </summary>
    public static class ClickGate
    {
        private const float RepeatSeconds = 0.35f;
        private static GameObject s_last;
        private static float s_lastTime = -1f;

        /// <summary>For pointer click handlers: a finger ray's click already passed the gate.</summary>
        public static bool Allow(GameObject target, PointerEventData eventData) =>
            (eventData != null && FingerRay.IsRayPointer(eventData.pointerId)) || Allow(target);

        public static bool Allow(GameObject target, bool fromRay = false)
        {
            if (target == null) return true;
            if (!fromRay && FingerRay.AnyTarget && !FingerRay.IsTarget(target)) return false;
            float now = Time.unscaledTime;
            if (target == s_last && now - s_lastTime < RepeatSeconds) return false;
            s_last = target;
            s_lastTime = now;
            return true;
        }
    }
}
