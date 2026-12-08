using UnityEngine;

// OnAnimatorIK only reaches the object that holds the Animator: forward it to the SoldierBody.
public class SoldierIKRelay : MonoBehaviour
{
    public SoldierBody body;
    void OnAnimatorIK(int layer) { if (body != null) body.OnIK(layer); }
}
