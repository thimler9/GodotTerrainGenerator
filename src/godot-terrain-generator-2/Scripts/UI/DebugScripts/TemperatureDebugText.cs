using Godot;
using System;
using System.Diagnostics;

public partial class TemperatureDebugText : Label
{
    [Export]
    public float DistForRecalculation = 3.0f;

    private TestVoxelOctree VoxelOctree;
    private Vector3 LastPosition;

    // Called when the node enters the scene tree for the first time.
    public override void _Ready()
    {
    }

    // Called every frame. 'delta' is the elapsed time since the previous frame.
    public override void _Process(double delta)
    {
        VoxelOctree = GetTree().CurrentScene.GetNodeOrNull<TestVoxelOctree>("VoxelOctree");
        if (VoxelOctree != null)
        {
            Vector3 currentPosition = VoxelOctree.CameraRigidBody3D.Position;

            if (currentPosition.DistanceSquaredTo(LastPosition) >= DistForRecalculation * DistForRecalculation)
            {
                float temperature = VoxelOctree.SDFPipeline.CPUSDFPipeline.GetTemperatureAtPosition(currentPosition);
                LastPosition = currentPosition;
                SetText($"Temperature at camera: {temperature}");
            }
        }
        else
        {
            SetText("Voxel Octree Node Not Found");
        }
    }
}
