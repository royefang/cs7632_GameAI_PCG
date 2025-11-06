using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime-only tiler that clones the origin Terrain and generates a seamless grid of neighbor tiles.
/// Keep all authoring in PCGTerrain (editor). This component runs only in play mode.
/// </summary>
[DisallowMultipleComponent]
public class PCGTerrainRuntimeTiler : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Origin Terrain that you authored in the editor with PCGTerrain attached.")]
    public Terrain originTerrain;

    [Tooltip("The PCGTerrain on the origin tile. Must be the root node you authored.")]
    public PCGTerrain originPCG;

    [Header("Grid Size (tiles)")]
    [Min(0)] public int tilesXPos = 0;
    [Min(0)] public int tilesXNeg = 0;
    [Min(0)] public int tilesZPos = 0;
    [Min(0)] public int tilesZNeg = 0;

    [Header("Placement")]
    [Tooltip("Optional parent for all spawned tiles. Defaults to this GameObject.")]
    public Transform tilesParent;

    [Header("Clone Settings")]
    [Tooltip("Clone the TerrainData from origin so resolution and size match exactly.")]
    public bool cloneTerrainData = true;

    void Awake()
    {
        // Default parent
        if (tilesParent == null)
            tilesParent = transform;

        // Auto-find originTerrain if not assigned
        if (originTerrain == null)
            originTerrain = GetComponent<Terrain>();

        // Auto-find originPCG if not assigned
        if (originPCG == null)
            originPCG = GetComponent<PCGTerrain>();
    }

    void Start()
    {
        if (!Application.isPlaying)
            return;

        if (originTerrain == null || originPCG == null)
        {
            Debug.LogError($"{nameof(PCGTerrainRuntimeTiler)} requires a Terrain and PCGTerrain on the same GameObject, or explicit assignments.");
            return;
        }

        // Generate origin with deferred LOD so normals can be recomputed after neighbor hookup
        var modifiedTerrains = new List<Terrain>();
        originPCG.GenerateHeightsForTerrain(originTerrain, 0f, 0f, 0f, deferLOD: true);
        modifiedTerrains.Add(originTerrain);

        GenerateGrid(modifiedTerrains);
    }

    void GenerateGrid(List<Terrain> modifiedTerrains = null)
    {
        var tdOrigin = originTerrain.terrainData;
        Vector3 size = tdOrigin.size;

        // Track grid for neighbor hookup
        var grid = new Dictionary<Vector2Int, Terrain>();
        grid[new Vector2Int(0, 0)] = originTerrain;

        // Spawn neighbors
        for (int dz = -tilesZNeg; dz <= tilesZPos; dz++)
        {
            for (int dx = -tilesXNeg; dx <= tilesXPos; dx++)
            {
                if (dx == 0 && dz == 0) continue;

                var td = cloneTerrainData ? Instantiate(tdOrigin) : tdOrigin;

                // Create a clean Terrain GameObject with a Terrain and TerrainCollider already attached
                var go = Terrain.CreateTerrainGameObject(td);
                go.name = $"Terrain_{dx}_{dz}";
                go.transform.SetParent(tilesParent, worldPositionStays: true);
                go.transform.position = originTerrain.transform.position + new Vector3(dx * size.x, 0f, dz * size.z);

                var t = go.GetComponent<Terrain>();
                // Copy visual/runtime settings from origin
                t.basemapDistance = originTerrain.basemapDistance;
                t.drawInstanced = originTerrain.drawInstanced;
                t.heightmapPixelError = originTerrain.heightmapPixelError;
                t.materialTemplate = originTerrain.materialTemplate;

                // Generate heights for this neighbor using additive tile offsets
                originPCG.GenerateHeightsForTerrain(t, dx, dz, 0f, deferLOD: true);
                if (modifiedTerrains != null) modifiedTerrains.Add(t);

                grid[new Vector2Int(dx, dz)] = t;
            }
        }

        // Hook up neighbors for LOD and normals continuity
        foreach (var kv in grid)
        {
            var key = kv.Key;
            grid.TryGetValue(new Vector2Int(key.x - 1, key.y), out var left);
            grid.TryGetValue(new Vector2Int(key.x + 1, key.y), out var right);
            grid.TryGetValue(new Vector2Int(key.x, key.y + 1), out var top);
            grid.TryGetValue(new Vector2Int(key.x, key.y - 1), out var bottom);
            kv.Value.SetNeighbors(left, top, right, bottom);
        }

        // Apply the delayed heightmap modifications so normals and LOD update with neighbor awareness
        if (modifiedTerrains != null)
        {
            foreach (var t in modifiedTerrains)
            {
                if (t != null)
                    t.ApplyDelayedHeightmapModification();
            }
        }
    }
}