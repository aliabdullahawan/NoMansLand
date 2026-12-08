using System.Collections.Generic;
using UnityEngine;

// One swinging door leaf (set up by the map builder). It turns around a hinge line on one edge of its own bounds.
// Whether it is open lives in DoorSystem (networked); this component only animates towards that state.
public class Door : MonoBehaviour
{
    public int id = -1;
    [Tooltip("Swing angle in degrees; the sign picks the direction (inwards).")]
    public float openAngle = 95f;
    [Tooltip("Hinge point in this transform's local space (on the door's edge).")]
    public Vector3 hingeLocal;
    public bool startOpen;

    static readonly Dictionary<int, Door> ById = new Dictionary<int, Door>();
    public static IEnumerable<Door> All => ById.Values;
    public static Door Find(int id) => ById.TryGetValue(id, out var d) ? d : null;

    Vector3 _closedPos, _hingeP, _axis;
    Quaternion _closedRot;
    float _t;            // 0 closed .. 1 open, eased
    Collider _col;

    public bool IsOpen => DoorSystem.IsOpen(id, startOpen);
    public Vector3 Center => _col != null ? _col.bounds.center : transform.position;

    void Awake()
    {
        _closedPos = transform.localPosition;
        _closedRot = transform.localRotation;
        _hingeP = _closedPos + _closedRot * Vector3.Scale(hingeLocal, transform.localScale);
        _axis = _closedRot * Vector3.up;
        _col = GetComponent<Collider>();
        _t = startOpen ? 1f : 0f;
        Apply();
    }

    void OnEnable() { if (id >= 0) ById[id] = this; }
    void OnDisable() { if (id >= 0 && ById.TryGetValue(id, out var d) && d == this) ById.Remove(id); }

    void Update()
    {
        float target = IsOpen ? 1f : 0f;
        if (_t == target) return;
        _t = Mathf.MoveTowards(_t, target, Time.deltaTime * 1.7f);
        Apply();
    }

    void Apply()
    {
        float e = _t * _t * (3f - 2f * _t);
        var r = Quaternion.AngleAxis(openAngle * e, _axis);
        transform.localRotation = r * _closedRot;
        transform.localPosition = _hingeP + r * (_closedPos - _hingeP);
    }
}
