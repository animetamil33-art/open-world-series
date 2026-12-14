using Godot;

namespace OpenWorldSeries;

/// <summary>b83 evidence: the generator-10 coast. Finds where the land crosses sea level near the spawn
/// square, prints the height profile from inland out under the water, and takes a shot from the beach
/// looking out to sea so the beach band and the waterline can be seen.</summary>
public partial class CoastProbe : Node
{
    public Main Game;
    int pass, fail;
    void Check(bool ok, string what) { if (ok) pass++; else fail++; GD.Print($"OWSCOAST {(ok ? "PASS" : "FAIL")} {what}"); }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    async System.Threading.Tasks.Task Settle()
    {
        var stream = GetTree().Root.FindChild("TerrainFar", true, false) as FarTerrainStreamer;
        for (int i = 0; i < 200; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (stream == null) continue;
            if (stream.Settled && stream.HasCompleteCoverage(new Vector2(Game.PlayerNode.X, Game.PlayerNode.Z))) break;
        }
        await Frames(6);
    }

    public override async void _Ready()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Game.SetState(GameState.Game);
        Game.DropSpawnCover();
        var p = Game.PlayerNode;
        p.SetProcess(false);
        await Settle();

        float sea = WorldSettings.WaterY;
        // walk a line out from the spawn until the land crosses sea level, then keep going into the water
        float bestX = 0, bestZ = 0; bool got = false; float bestSlope = 1e9f;
        for (int a = 0; a < 24; a++)
        {
            float ang = a * Mathf.Tau / 24f;
            for (float r = 200; r < 6000; r += 20f)
            {
                float x = Mathf.Cos(ang) * r, z = Mathf.Sin(ang) * r;
                float h = Gen10Terrain.HeightD(x, z);
                float hIn = Gen10Terrain.HeightD(x - Mathf.Cos(ang) * 30f, z - Mathf.Sin(ang) * 30f);
                if (h < sea - 0.2f && hIn > sea + 0.6f)
                {
                    float slope = Mathf.Abs(hIn - h);
                    if (slope < bestSlope) { bestSlope = slope; bestX = x; bestZ = z; got = true; }
                    break;
                }
            }
        }
        if (!got) { GD.Print("OWSCOAST FAIL no coastline found near spawn"); GD.Print("OWSCOASTDONE pass=0 fail=1"); GetTree().Quit(1); return; }

        float dirX = bestX, dirZ = bestZ;
        float len = Mathf.Sqrt(dirX * dirX + dirZ * dirZ);
        dirX /= len; dirZ /= len;
        GD.Print($"OWSCOAST shore=({bestX:F0},{bestZ:F0}) dir=({dirX:F2},{dirZ:F2}) sea={sea:F2}");

        // height profile across the waterline: -40 m inland to +60 m offshore
        for (int k = -40; k <= 60; k += 10)
        {
            float x = bestX + dirX * k, z = bestZ + dirZ * k;
            GD.Print($"OWSCOAST prof k={k,4} h={Gen10Terrain.HeightD(x, z):F2} base={Gen6Terrain.HeightD(x, z):F2}");
        }

        // beach width: from the waterline inland to where the sand ends (height 1.1 m), shaped vs base
        float ShapedWidth() { for (float r = 1; r < 300; r += 1f) if (Gen10Terrain.HeightD(bestX - dirX * r, bestZ - dirZ * r) > 1.1f) return r; return -1; }
        float BaseWidth() { for (float r = 1; r < 300; r += 1f) if (Gen6Terrain.HeightD(bestX - dirX * r, bestZ - dirZ * r) > 1.1f) return r; return -1; }
        float shapedW = ShapedWidth(), baseW = BaseWidth();
        float hShelf = Gen10Terrain.HeightD(bestX + dirX * 20f, bestZ + dirZ * 20f);
        float hShelfBase = Gen6Terrain.HeightD(bestX + dirX * 20f, bestZ + dirZ * 20f);
        float hDeep = Gen10Terrain.HeightD(bestX + dirX * 120f, bestZ + dirZ * 120f);
        GD.Print($"OWSCOAST beachWidth shaped={shapedW:F0} base={baseW:F0} shelf20 shaped={hShelf:F2} base={hShelfBase:F2} deep120={hDeep:F2}");
        Check(shapedW > 8f, "there is a sand beach band above the waterline");
        Check(shapedW > baseW + 3f, "the beach is wider than the unshaped terrain would give");
        Check(hShelf > hShelfBase + 0.4f, "the seabed just offshore is a shallower shelf than before");
        Check(sea - hDeep > sea - hShelf, "the water deepens further out");

        // stand on the beach and look out to sea
        // stand on the beach, back from the waterline, and look along the shore so the sand, the
        // waterline and the sea are all in frame
        // walk inland from the offshore point to the waterline, then 30 m further onto the beach.
        // the camera sits 14 m up so the sand strip, the waterline and the open sea all read at once.
        float sideX = -dirZ, sideZ = dirX;
        float bx = bestX, bz = bestZ, wx = bestX, wz = bestZ;
        for (float r = 0; r < 200; r += 1f)
        {
            float x = bestX - dirX * r, z = bestZ - dirZ * r;
            if (Gen10Terrain.HeightD(x, z) > sea + 0.05f) { wx = x; wz = z; break; }
        }
        bx = wx - dirX * 30f; bz = wz - dirZ * 30f;
        float by = Gen10Terrain.HeightD(bx, bz);
        float camY = by + 14f;
        p.Position = new Vector3((float)(bx - WorldOrigin.X), camY, (float)(bz - WorldOrigin.Z));
        p.Cam.LookAt(new Vector3((float)(wx + dirX * 18f + sideX * 26f - WorldOrigin.X), sea, (float)(wz + dirZ * 18f + sideZ * 26f - WorldOrigin.Z)));
        GD.Print($"OWSCOAST depthAt10m={Gen10Terrain.HeightD(wx + dirX * 10f, wz + dirZ * 10f) - sea:F2} depthAt20m={Gen10Terrain.HeightD(wx + dirX * 20f, wz + dirZ * 20f) - sea:F2}");
        GD.Print($"OWSCOAST camera at=({bx:F0},{bz:F0}) ground={by:F2} camY={camY:F2} waterline=({wx:F0},{wz:F0})");

        await Settle();
        await Frames(10);
        using (var im = Game.GetViewport().GetTexture().GetImage()) im.SavePng("/downloads/b85-sea-coast.png");
        // from above and out over the water, looking back at the beach: the pale shallow band along the
        // waterline fading into deeper blue, which is what the depth tint has to show
        float offX = -dirX, offZ = -dirZ;
        if (Gen10Terrain.HeightD(wx + offX * 40f, wz + offZ * 40f) > Gen10Terrain.HeightD(wx - offX * 40f, wz - offZ * 40f)) { offX = dirX; offZ = dirZ; }
        p.Position = new Vector3((float)(wx + offX * 55f - WorldOrigin.X), sea + 26f, (float)(wz + offZ * 55f - WorldOrigin.Z));
        p.Cam.LookAt(new Vector3((float)(wx - offX * 12f - WorldOrigin.X), sea, (float)(wz - offZ * 12f - WorldOrigin.Z)));
        await Frames(45);
        using (var im2 = Game.GetViewport().GetTexture().GetImage()) im2.SavePng("/downloads/b85-sea-shelf.png");
        GD.Print("OWSCOAST shelf shot saved");
        GD.Print($"OWSCOAST shot saved at=({bx:F0},{bz:F0})");

        // b147: what is actually drawn at the beach. Prints the terrain colour, the biome, and every drawn
        // mesh whose bounds contain the point, with its material and the colour uniform the shader starts from.
        void Surface(string label, float x, float z)
        {
            float h = Gen10Terrain.Height(x, z), lvl = Gen10Terrain.WaterLevel(x, z);
            var b = BiomeGenerator.BiomeAt(x, z, h, 0.2f);
            var gc = BiomeGenerator.GroundColorAt(x, z, h, 0.2f);
            var probe = new Vector3((float)(x - WorldOrigin.X), h + 0.05f, (float)(z - WorldOrigin.Z));
            string sheets = "";
            int found = 0;
            void Walk(Node n)
            {
                if (n is MeshInstance3D mi && GodotObject.IsInstanceValid(mi) && mi.IsVisibleInTree())
                {
                    var box = mi.GlobalTransform * mi.GetAabb();
                    if (Mathf.Abs(probe.X - box.GetCenter().X) < box.Size.X * 0.5f
                        && Mathf.Abs(probe.Z - box.GetCenter().Z) < box.Size.Z * 0.5f
                        && probe.Y >= box.Position.Y - 1.5f && probe.Y <= box.End.Y + 1.5f)
                    {
                        string mat = "none", col = "";
                        if (mi.MaterialOverride is ShaderMaterial sm)
                        {
                            mat = sm.Shader?.ResourcePath is { Length: > 0 } rp ? rp : "ShaderMaterial(inline)";
                            foreach (var u in new[] { "shallow", "mid", "deep", "coastal_color", "albedo" })
                            {
                                var v = sm.GetShaderParameter(u);
                                if (v.VariantType == Variant.Type.Color) { var c = v.AsColor(); col += $" {u}=#{c.ToHtml(false)}"; }
                                else if (v.VariantType == Variant.Type.Vector3)
                                {
                                    var w3 = v.AsVector3();
                                    var c3 = new Color(w3.X, w3.Y, w3.Z);
                                    col += $" {u}=#{c3.ToHtml(false)}(linear)";
                                }
                            }
                            // the sheet's own geometry at this point: nearest vertex in XZ and its height there
                            if (mi.Mesh is ArrayMesh am && am.GetSurfaceCount() > 0)
                            {
                                var arr = am.SurfaceGetArrays(0);
                                var verts = (Vector3[])arr[(int)Mesh.ArrayType.Vertex];
                                var uvs = (Vector2[])arr[(int)Mesh.ArrayType.TexUV];
                                float best = 1e9f; int bi = -1;
                                for (int i = 0; i < verts.Length; i++)
                                {
                                    float dx = verts[i].X - (float)(x - WorldOrigin.X), dz = verts[i].Z - (float)(z - WorldOrigin.Z);
                                    float d2 = dx * dx + dz * dz;
                                    if (d2 < best) { best = d2; bi = i; }
                                }
                                if (bi >= 0)
                                    col += $" nearestVertex=({verts[bi].X + (float)WorldOrigin.X:F1},{verts[bi].Y:F2},{verts[bi].Z + (float)WorldOrigin.Z:F1}) distXZ={Mathf.Sqrt(best):F1}m uvY={(uvs.Length > bi ? uvs[bi].Y : -1f):F3} verts={verts.Length}";
                            }
                        }
                        else if (mi.MaterialOverride is StandardMaterial3D st) { mat = "StandardMaterial3D"; col = $" albedo=#{st.AlbedoColor.ToHtml(false)}"; }
                        else if (mi.Mesh != null && mi.Mesh.GetSurfaceCount() > 0 && mi.Mesh.SurfaceGetMaterial(0) is StandardMaterial3D s2) { mat = s2.ResourceName is { Length: > 0 } rn ? rn : "StandardMaterial3D"; col = $" albedo=#{s2.AlbedoColor.ToHtml(false)}"; }
                        string chain = mi.Name;
                        for (var q2 = mi.GetParent(); q2 != null && q2 != GetTree().Root; q2 = q2.GetParent()) chain = q2.Name + "/" + chain;
                        sheets += $" [{chain} mat={mat}{col}]";
                        found++;
                    }
                }
                foreach (var ch in n.GetChildren()) Walk(ch);
            }
            foreach (var ch in GetTree().Root.GetChildren()) Walk(ch);
            GD.Print($"OWSSURF {label} at=({x:F1},{z:F1}) ground={h:F2} level={lvl:F2} biome={b} groundColour=#{gc.ToHtml(false)} meshes={found}{sheets}");
        }
        // b147: hide the sea plane and re-shoot the same camera. If the mint sheet goes, it was the plane.
        WaterGenerator seaNode = null;
        void FindSea(Node n) { if (n is WaterGenerator w) seaNode = w; foreach (var ch in n.GetChildren()) FindSea(ch); }
        FindSea(GetTree().Root);
        if (seaNode != null)
        {
            var box = seaNode.GlobalTransform * seaNode.GetAabb();
            GD.Print($"OWSSURF seaplane pos=({seaNode.Position.X:F0},{seaNode.Position.Y:F2},{seaNode.Position.Z:F0}) box=({box.Position.X:F0},{box.Position.Y:F2},{box.Position.Z:F0})..({box.End.X:F0},{box.End.Y:F2},{box.End.Z:F0}) containsBeach={bx >= box.Position.X && bx <= box.End.X && bz >= box.Position.Z && bz <= box.End.Z}");
            seaNode.Visible = false;
            await Frames(20);
            using (var im3 = Game.GetViewport().GetTexture().GetImage()) im3.SavePng("/downloads/b85-sea-coast-nosea.png");
            seaNode.Visible = true;
            GD.Print("OWSSURF nosea shot saved");
        }
        Surface("camera", bx, bz);
        Surface("ahead10", bx + dirX * 10f, bz + dirZ * 10f);
        Surface("waterline", wx, wz);
        Surface("offshore20", wx + dirX * 20f, wz + dirZ * 20f);

        GD.Print($"OWSCOASTDONE pass={pass} fail={fail}");
        GetTree().Quit(fail == 0 ? 0 : 1);
    }
}
