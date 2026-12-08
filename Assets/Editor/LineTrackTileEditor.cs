using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Inspector of a track tile: pick its type from pictures, turn it, or add a neighbour.
[CustomEditor(typeof(LineTrackTile)), CanEditMultipleObjects]
public class LineTrackTileEditor : Editor
{
    const float ThumbnailSize = 56f;

    public override void OnInspectorGUI()
    {
        LineTrackTile[] tiles = targets.Cast<LineTrackTile>().ToArray();
        LineTrack track = tiles[0].Track;
        if (track == null)
        {
            EditorGUILayout.HelpBox("A tile must be a direct child of a LineTrack.", MessageType.Warning);
            return;
        }

        EditorGUILayout.HelpBox("Move (W) or rotate (E) the tile and it snaps to the grid. Ctrl+D copies it, " +
            "Delete removes it.", MessageType.Info);
        if (tiles.Length == 1 && track.TileAt(track.CellAt(tiles[0].transform.localPosition), tiles[0]) != null)
            EditorGUILayout.HelpBox("Another tile is in the same cell.", MessageType.Warning);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Turn left")) Turn(tiles, -1);
            if (GUILayout.Button("Turn right")) Turn(tiles, 1);
        }

        if (tiles.Length == 1)
        {
            EditorGUILayout.LabelField("Add a copy next to this tile");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Left")) AddNeighbour(tiles[0], Vector2Int.left);
                if (GUILayout.Button("Up (+Z)")) AddNeighbour(tiles[0], Vector2Int.up);
                if (GUILayout.Button("Down")) AddNeighbour(tiles[0], Vector2Int.down);
                if (GUILayout.Button("Right")) AddNeighbour(tiles[0], Vector2Int.right);
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Tile type");
        DrawPalette(track, tiles);
    }

    static void DrawPalette(LineTrack track, LineTrackTile[] tiles)
    {
        int perRow = Mathf.Max(1, (int)((EditorGUIUtility.currentViewWidth - 30f) / (ThumbnailSize + 4f)));
        int shown = 0;
        EditorGUILayout.BeginHorizontal();
        for (int type = 1; type < track.TileTypeCount; type++)
        {
            if (!track.HasType(type)) continue;
            if (shown > 0 && shown % perRow == 0)
            {
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
            }
            shown++;

            Color previous = GUI.backgroundColor;
            if (tiles.All(tile => tile.Type == type)) GUI.backgroundColor = new Color(0.2f, 0.65f, 1f);
            var content = new GUIContent(track.MaterialFor(type).GetTexture("_BaseMap"), "Tile Type #" + type);
            if (GUILayout.Button(content, GUILayout.Width(ThumbnailSize), GUILayout.Height(ThumbnailSize)))
                SetType(tiles, type);
            GUI.backgroundColor = previous;
        }
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    static void SetType(LineTrackTile[] tiles, int type)
    {
        foreach (LineTrackTile tile in tiles)
        {
            Undo.RecordObjects(new Object[] { tile, tile.gameObject, tile.GetComponent<MeshRenderer>() },
                "Change tile type");
            tile.Type = type;
            MarkChanged(tile);
        }
    }

    static void Turn(LineTrackTile[] tiles, int turns)
    {
        foreach (LineTrackTile tile in tiles)
        {
            Undo.RecordObject(tile.transform, "Turn tile");
            tile.transform.localRotation = LineTrackTile.Rotation(tile.Turns + turns);
            MarkChanged(tile);
        }
    }

    // Selects the new tile, so that a run of track can be laid by clicking the same button.
    static void AddNeighbour(LineTrackTile tile, Vector2Int step)
    {
        LineTrack track = tile.Track;
        Vector2Int cell = track.CellAt(tile.transform.localPosition) + step;
        LineTrackTile neighbour = track.TileAt(cell);
        if (neighbour == null)
        {
            neighbour = track.SetTile(cell, tile.Type, tile.Turns);
            Undo.RegisterCreatedObjectUndo(neighbour.gameObject, "Add tile");
            MarkChanged(neighbour);
        }
        Selection.activeGameObject = neighbour.gameObject;
    }

    static void MarkChanged(LineTrackTile tile)
    {
        EditorUtility.SetDirty(tile);
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
    }
}
