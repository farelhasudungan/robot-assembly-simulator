using UnityEngine;

// One tile of a LineTrack. In the editor it snaps to the track's grid and to quarter turns whenever its
// transform is changed.
[ExecuteAlways, DisallowMultipleComponent]
public class LineTrackTile : MonoBehaviour
{
    [SerializeField] int type = 2;

    public int Type
    {
        get { return type; }
        set
        {
            type = value;
            ApplyType();
        }
    }

    public LineTrack Track
    {
        get { return transform.parent != null ? transform.parent.GetComponent<LineTrack>() : null; }
    }

    public int Turns
    {
        get
        {
            // The top edge of the texture points to +Z when the tile is not turned.
            Vector3 top = transform.localRotation * Vector3.up;
            return Mathf.RoundToInt(Mathf.Atan2(top.x, top.z) / (Mathf.PI * 0.5f)) & 3;
        }
    }

    // The quad stands upright facing -Z: lay it flat, then turn it.
    public static Quaternion Rotation(int turns)
    {
        return Quaternion.Euler(90f, (turns & 3) * 90f, 0f);
    }

    public void Snap()
    {
        LineTrack track = Track;
        if (track == null) return;

        Vector3 position = track.CellPosition(track.CellAt(transform.localPosition));
        Quaternion rotation = Rotation(Turns);
        var scale = new Vector3(track.TileSize, track.TileSize, 1f);
        // Only write what differs, so that loading a tidy scene does not change it.
        if ((transform.localPosition - position).sqrMagnitude > 1e-10f) transform.localPosition = position;
        if (Quaternion.Angle(transform.localRotation, rotation) > 0.01f) transform.localRotation = rotation;
        if ((transform.localScale - scale).sqrMagnitude > 1e-10f) transform.localScale = scale;
        transform.hasChanged = false;
    }

    public void ApplyType()
    {
        LineTrack track = Track;
        if (track == null || !track.HasType(type)) return;
        GetComponent<MeshRenderer>().sharedMaterial = track.MaterialFor(type);
        name = "Tile_" + type.ToString("00");
    }

#if UNITY_EDITOR
    // Edit mode Update only runs when Unity redraws the scene, so listen to the editor's loop instead.
    void OnEnable()
    {
        UnityEditor.EditorApplication.update += SnapIfMoved;
    }

    void OnDisable()
    {
        UnityEditor.EditorApplication.update -= SnapIfMoved;
    }

    void SnapIfMoved()
    {
        // A tile deleted during this editor tick is still called once.
        if (this != null && !Application.isPlaying && transform.hasChanged) Snap();
    }

    void OnDrawGizmosSelected()
    {
        if (Track != null) Track.DrawGrid();
    }
#endif
}
