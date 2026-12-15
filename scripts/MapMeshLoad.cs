using Godot;

/// <summary>
/// Loads an authored mesh from a file at runtime, so a 3D model can be baked and imported without an editor step.
/// GLB and GLTF go through the engine's own GltfDocument, which ships with Godot and needs no extra library.
/// OBJ has no runtime loader in this engine - the editor imports it at import time - so it is refused with a clear
/// line rather than half-loaded.
/// </summary>
public static class MapMeshLoad
{
    public static Node3D Load(string path)
    {
        string ext = path.GetExtension().ToLowerInvariant();
        if (ext == "obj")
        {
            GD.Print($"OWSMAPMESH refused={path} reason=obj has no runtime loader in Godot; export it as glb or gltf");
            return null;
        }
        if (ext != "glb" && ext != "gltf")
        {
            GD.Print($"OWSMAPMESH refused={path} reason=only glb and gltf are supported");
            return null;
        }
        var doc = new GltfDocument();
        var state = new GltfState();
        // read the bytes ourselves: an absolute path outside res:// is not something AppendFromFile resolves
        byte[] bytes;
        try { bytes = System.IO.File.ReadAllBytes(path); }
        catch (System.Exception e) { GD.Print($"OWSMAPMESH cannot read {path}: {e.Message}"); return null; }
        var err = doc.AppendFromBuffer(bytes, path.GetBaseDir(), state);
        if (err != Error.Ok) { GD.Print($"OWSMAPMESH load failed={path} err={err}"); return null; }
        var scene = doc.GenerateScene(state) as Node3D;
        if (scene == null) { GD.Print($"OWSMAPMESH scene not a Node3D={path}"); return null; }
        int meshes = 0; void Count(Node n) { if (n is MeshInstance3D) meshes++; foreach (var c in n.GetChildren()) Count(c); }
        Count(scene);
        GD.Print($"OWSMAPMESH loaded={path} meshes={meshes}");
        return scene;
    }
}
