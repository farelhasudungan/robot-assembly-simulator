using UnityEngine;

// A line follower track on a grid of square tiles. The LineTrackTile children are the layout: move,
// duplicate, rotate or delete them in the Scene view and they snap to the grid. Cell (0, 0) is centred
// on this object, x runs along +X and y along +Z.
public class LineTrack : MonoBehaviour
{
    [SerializeField, Tooltip("Edge length in metres. The printed tiles are 200 mm.")]
    float tileSize = 0.2f;
    [SerializeField, Tooltip("Height of the tiles above this object.")]
    float surfaceHeight = 0.0045f;
    [SerializeField, Tooltip("Size of the grid drawn in the Scene view, in cells. Tiles may go outside it.")]
    Vector2Int gridCells = new Vector2Int(29, 17);

    [SerializeField] Mesh quad;
    [SerializeField, Tooltip("Indexed by Tile Type # from linefollowtiles.pdf.")]
    Material[] tileMaterials = new Material[0];

    public float TileSize { get { return tileSize; } }
    public int TileTypeCount { get { return tileMaterials.Length; } }

    public bool HasType(int type)
    {
        return type > 0 && type < tileMaterials.Length && tileMaterials[type] != null;
    }

    public Material MaterialFor(int type)
    {
        return HasType(type) ? tileMaterials[type] : null;
    }

    public void SetTileAssets(Mesh tileMesh, Material[] materialsByType)
    {
        quad = tileMesh;
        tileMaterials = materialsByType;
    }

    public Vector2Int CellAt(Vector3 localPosition)
    {
        return new Vector2Int(Mathf.RoundToInt(localPosition.x / tileSize),
            Mathf.RoundToInt(localPosition.z / tileSize));
    }

    public Vector3 CellPosition(Vector2Int cell)
    {
        return new Vector3(cell.x * tileSize, surfaceHeight, cell.y * tileSize);
    }

    public LineTrackTile TileAt(Vector2Int cell, LineTrackTile ignore = null)
    {
        foreach (Transform child in transform)
        {
            var tile = child.GetComponent<LineTrackTile>();
            if (tile != null && tile != ignore && CellAt(child.localPosition) == cell) return tile;
        }
        return null;
    }

    // Places or replaces the tile of a cell. Turns are clockwise quarter turns seen from above.
    public LineTrackTile SetTile(Vector2Int cell, int type, int turns = 0)
    {
        LineTrackTile tile = TileAt(cell);
        if (tile == null)
        {
            var go = new GameObject();
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            go.AddComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tile = go.AddComponent<LineTrackTile>();
        }
        tile.transform.localPosition = CellPosition(cell);
        tile.transform.localRotation = LineTrackTile.Rotation(turns);
        tile.Type = type;
        tile.Snap();
        return tile;
    }

    public void RemoveTile(Vector2Int cell)
    {
        LineTrackTile tile = TileAt(cell);
        if (tile == null) return;
        // Destroy is delayed to the end of the frame, so detach first.
        tile.transform.SetParent(null);
        if (Application.isPlaying) Destroy(tile.gameObject);
        else DestroyImmediate(tile.gameObject);
    }

    public void DrawGrid()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.1f, 0.6f, 1f, 0.5f);
        // Lines run between cells, around the cell that is centred on the object.
        float minX = (-(gridCells.x / 2) - 0.5f) * tileSize;
        float minZ = (-(gridCells.y / 2) - 0.5f) * tileSize;
        float maxX = minX + gridCells.x * tileSize;
        float maxZ = minZ + gridCells.y * tileSize;
        for (int i = 0; i <= gridCells.x; i++)
        {
            float x = minX + i * tileSize;
            Gizmos.DrawLine(new Vector3(x, surfaceHeight, minZ), new Vector3(x, surfaceHeight, maxZ));
        }
        for (int i = 0; i <= gridCells.y; i++)
        {
            float z = minZ + i * tileSize;
            Gizmos.DrawLine(new Vector3(minX, surfaceHeight, z), new Vector3(maxX, surfaceHeight, z));
        }
    }

    void OnDrawGizmosSelected()
    {
        DrawGrid();
    }
}
