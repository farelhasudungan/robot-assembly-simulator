using System.Collections.Generic;
using UnityEngine;

// A line follower track on a grid of square tiles. The LineTrackTile children are the layout: move,
// duplicate, rotate or delete them in the Scene view and they snap to the grid. Cell (0, 0) is centred
// on this object, x runs along +X and y along +Z.
public class LineTrack : MonoBehaviour
{
    [SerializeField, Tooltip("Edge length in metres. The printed tiles are 200 mm; the game uses 400 mm so that the " +
        "35 cm wide line follower fits on one tile.")]
    float tileSize = 0.2f;
    [SerializeField, Tooltip("Height of the tiles above this object.")]
    float surfaceHeight = 0.0045f;
    [SerializeField, Tooltip("Size of the grid drawn in the Scene view, in cells. Tiles may go outside it.")]
    Vector2Int gridCells = new Vector2Int(29, 17);

    [SerializeField, Tooltip("Cells the player can edit in game (F inside the area). The white board covers them.")]
    RectInt editArea = new RectInt(-3, -3, 7, 7);

    [SerializeField] Mesh quad;
    [SerializeField, Tooltip("Indexed by Tile Type # from linefollowtiles.pdf.")]
    Material[] tileMaterials = new Material[0];

    public float TileSize { get { return tileSize; } }
    public float SurfaceHeight { get { return surfaceHeight; } }
    public int TileTypeCount { get { return tileMaterials.Length; } }

    // Centre of the edit area on the track surface, in the track's local space.
    public Vector3 EditAreaCentre
    {
        get
        {
            return new Vector3((editArea.xMin - 0.5f + editArea.width * 0.5f) * tileSize, surfaceHeight,
                (editArea.yMin - 0.5f + editArea.height * 0.5f) * tileSize);
        }
    }

    // Width (x) and depth (y, along Z) of the edit area in metres.
    public Vector2 EditAreaSize
    {
        get { return new Vector2(editArea.width * tileSize, editArea.height * tileSize); }
    }

    public RectInt EditArea
    {
        get { return editArea; }
        set { editArea = value; }
    }

    // The tile types that have a material, in ascending order.
    public List<int> AvailableTypes()
    {
        var types = new List<int>();
        for (int type = 1; type < tileMaterials.Length; type++)
        {
            if (HasType(type)) types.Add(type);
        }
        return types;
    }

    public Texture TextureFor(int type)
    {
        Material material = MaterialFor(type);
        return material != null ? material.GetTexture("_BaseMap") : null;
    }

    // True when a world position is over the edit area, grown by margin metres, and less than 2.5 m above it.
    public bool IsOverEditArea(Vector3 worldPosition, float margin)
    {
        Vector3 local = transform.InverseTransformPoint(worldPosition);
        float minX = (editArea.xMin - 0.5f) * tileSize - margin;
        float maxX = (editArea.xMax - 0.5f) * tileSize + margin;
        float minZ = (editArea.yMin - 0.5f) * tileSize - margin;
        float maxZ = (editArea.yMax - 0.5f) * tileSize + margin;
        return local.x >= minX && local.x <= maxX && local.z >= minZ && local.z <= maxZ &&
            local.y > -0.5f && local.y < 2.5f;
    }

    public bool HasType(int type)
    {
        return type > 0 && type < tileMaterials.Length && tileMaterials[type] != null;
    }

    public Material MaterialFor(int type)
    {
        return HasType(type) ? tileMaterials[type] : null;
    }

    // Changes the tile size and the edit area together. Placed tiles keep their cells, so the caller
    // normally clears them first. The Scene view grid is grown to cover the area.
    public void SetGrid(float size, RectInt area)
    {
        tileSize = size;
        editArea = area;
        int halfX = Mathf.Max(Mathf.Abs(area.xMin), Mathf.Abs(area.xMax - 1));
        int halfZ = Mathf.Max(Mathf.Abs(area.yMin), Mathf.Abs(area.yMax - 1));
        gridCells = new Vector2Int(halfX * 2 + 3, halfZ * 2 + 3);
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

        // The edit area, which is also the box the player stands in to press F.
        Gizmos.color = new Color(1f, 0.7f, 0.1f, 0.9f);
        var size = new Vector3(editArea.width * tileSize, 2.5f, editArea.height * tileSize);
        var centre = new Vector3((editArea.xMin - 0.5f) * tileSize + size.x * 0.5f, size.y * 0.5f,
            (editArea.yMin - 0.5f) * tileSize + size.z * 0.5f);
        Gizmos.DrawWireCube(centre, size);
    }

    void OnDrawGizmosSelected()
    {
        DrawGrid();
    }
}
