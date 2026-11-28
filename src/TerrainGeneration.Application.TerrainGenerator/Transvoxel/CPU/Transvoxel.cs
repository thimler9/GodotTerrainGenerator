using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Security.Cryptography;
using System.Transactions;
using TerrainGeneration.Utilities.Math.Extensions;

namespace TerrainGeneration.Application.TerrainGenerator.Transvoxel.CPU;
public class Transvoxel
{
    private const uint EDGE_TABLE_INDEX = 0;
    private const uint EDGE_TO_VERTICES_INDEX = 256;
    private const uint NUM_TRI_INDEX = 280;
    private const uint TRIANGLE_LOOKUP_INDEX = 536;

    [StructLayout(LayoutKind.Sequential)]
    private struct MarchingCubesTriangle
    {
        public Godot.Vector3 Vertex0 { get; set; }
        public Godot.Vector3 Vertex1 { get; set; }
        public Godot.Vector3 Vertex2 { get; set; }
        public MarchingCubesTriangle(Godot.Vector3 vertex0, Godot.Vector3 vertex1, Godot.Vector3 vertex2)
        {
            Vertex0 = vertex0;
            Vertex1 = vertex1;
            Vertex2 = vertex2;
        }
    }

    private readonly Vector256<int> EdgeStartCornersLow, EdgeEndCornersLow;
    private readonly Vector256<int> EdgeStartCornersHigh, EdgeEndCornersHigh;

    public Transvoxel()
    {
        var edgeStartCorners = new int[16];
        var edgeEndCorners = new int[16];
        for (int edge = 0; edge < 12; edge++)
        {
            edgeStartCorners[edge] = (int)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + edge * 2];
            edgeEndCorners[edge] = (int)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + edge * 2 + 1];
        }
        // Lanes 12-15 stay 0 (padding, never read).
        EdgeStartCornersLow = Vector256.Create(edgeStartCorners, 0);
        EdgeStartCornersHigh = Vector256.Create(edgeStartCorners, 8);
        EdgeEndCornersLow = Vector256.Create(edgeEndCorners, 0);
        EdgeEndCornersHigh = Vector256.Create(edgeEndCorners, 8);
    }

    /// <summary>
    /// Returns a list of vertices for the given SDF using the Transvoxel algorithm.
    /// </summary>
    /// <param name="transvoxelParameters"></param>
    /// <param name="sdf"></param>
    /// <returns></returns>
    public Godot.Vector3[] GenerateMarchingCubes(TransvoxelParameters transvoxelParameters, float[] sdf, Godot.Vector3? chunkOffset)
    {
        List<MarchingCubesTriangle> triangles = new List<MarchingCubesTriangle>();
        uint lod = transvoxelParameters.Lod;
        uint numCells = transvoxelParameters.ChunkSize / transvoxelParameters.Lod;

        for (int x = 0; x < numCells; x++)
        {
            for (uint y = 0; y < numCells; y++)
            {
                for (uint z = 0; z < numCells; z++)
                {
                    uint tempX = (uint)x * lod;
                    uint tempY = y * lod;
                    uint tempZ = z * lod;

                    uint adjustedSize = transvoxelParameters.ChunkSize / lod + 2; // this is the size of the sdf length

                    Godot.Vector4[] currentVertices = new Godot.Vector4[8]
                    {
                        new Godot.Vector4(tempX, tempY, tempZ, sdf[x + y * adjustedSize + z * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX, tempY + lod, tempZ, sdf[x + (y + 1) * adjustedSize + z * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX + lod, tempY + lod, tempZ, sdf[(x + 1) + (y + 1) * adjustedSize + z * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX + lod, tempY, tempZ, sdf[(x + 1) + y * adjustedSize + z * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX, tempY, tempZ + lod, sdf[x + y * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX, tempY + lod, tempZ + lod, sdf[x + (y + 1) * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX + lod, tempY + lod, tempZ + lod, sdf[(x + 1) + (y + 1) * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                        new Godot.Vector4(tempX + lod, tempY, tempZ + lod, sdf[(x + 1) + y * adjustedSize + (z + 1) * adjustedSize * adjustedSize])
                    };

                    uint edgeIndex = 0;
                    uint edgeCut = 0;
                    Godot.Vector3[] triangleVertices = new Godot.Vector3[12];

                    for (int i = 7; i >= 0; i--)
                    {
                        uint vertexValue = currentVertices[i].W >= 0.0f ? 1u : 0u;
                        edgeIndex |= vertexValue;
                        edgeIndex <<= 1;
                    }
                    edgeIndex >>= 1;
                    edgeCut = (uint)LookupTables.LookupTablesData[EDGE_TABLE_INDEX + edgeIndex];

                    if (edgeCut == 0)
                    {
                        continue;
                    }

                    for (int j = 0; j < 12; j++)
                    {
                        uint firstVoxelIndex = (uint)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + j * 2];
                        uint secondVoxelIndex = (uint)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + j * 2 + 1];
                        Godot.Vector4 v0 = currentVertices[firstVoxelIndex];
                        Godot.Vector4 v1 = currentVertices[secondVoxelIndex];
                        float t = v0.W / (v0.W - v1.W);

                        Godot.Vector4 interpolatedVertex = v0.Lerp(v1, t);
                        triangleVertices[j] = new Godot.Vector3(interpolatedVertex.X, interpolatedVertex.Y, interpolatedVertex.Z);
                    }

                    for (int i = 0; i < LookupTables.LookupTablesData[NUM_TRI_INDEX + edgeIndex]; i++)
                    {
                        int index0 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + i * 3 + 2];
                        int index1 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + i * 3 + 1];
                        int index2 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + i * 3 ];

                        Godot.Vector3 vertex0 = triangleVertices[index0] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);
                        Godot.Vector3 vertex1 = triangleVertices[index1] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);
                        Godot.Vector3 vertex2 = triangleVertices[index2] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);

                        triangles.Add(new MarchingCubesTriangle(vertex0, vertex1, vertex2));
                    }

                }
            }
        }

        MarchingCubesTriangle[] triangleArray = triangles.ToArray();
        Godot.Vector3[] output = MemoryMarshal.Cast<MarchingCubesTriangle, Godot.Vector3>(triangleArray.AsSpan()).ToArray();

        return output;
    }


    public Godot.Vector3[] GenerateMarchingCubesSIMD(TransvoxelParameters transvoxelParameters, float[] sdf, Godot.Vector3? chunkOffset)
    {
        List<MarchingCubesTriangle> triangles = new List<MarchingCubesTriangle>();
        uint numCellsInOneDim = transvoxelParameters.ChunkSize / transvoxelParameters.Lod;
        uint numCells = numCellsInOneDim * numCellsInOneDim * numCellsInOneDim;
        Vector<uint> numCellsInOneDimensionVector = new Vector<uint>(numCellsInOneDim);

        uint width = (uint)Vector<float>.Count; // Get the width of the SIMD vector
        uint adjustedSize = transvoxelParameters.ChunkSize / transvoxelParameters.Lod + 2;

        uint lod = transvoxelParameters.Lod;
        Vector<uint> lodVector = new Vector<uint>(transvoxelParameters.Lod);
        Span<uint> edgeCutValues = stackalloc uint[Vector<uint>.Count];

        // Used for creating the current vertices
        Span<Vector<uint>> currentVerticesX = stackalloc Vector<uint>[8];
        Span<Vector<uint>> currentVerticesY = stackalloc Vector<uint>[8];
        Span<Vector<uint>> currentVerticesZ = stackalloc Vector<uint>[8];
        Span<float> currentFloatsW = stackalloc float[(int)(8u * width)];
        Span<Vector<float>> currentVerticesW = MemoryMarshal.Cast<float, Vector<float>>(currentFloatsW);

        // Corner data in structure-of-arrays form. Index = corner 0-7.
        Span<float> cornerXScratch = stackalloc float[8];
        Span<float> cornerYScratch = stackalloc float[8];
        Span<float> cornerZScratch = stackalloc float[8];
        Span<float> cornerValueScratch = stackalloc float[8];

        // Interpolated edge vertices. Index = edge 0-11 (16 long for the second half's full vector write).
        Span<float> edgeVertexX = stackalloc float[16];
        Span<float> edgeVertexY = stackalloc float[16];
        Span<float> edgeVertexZ = stackalloc float[16];

        Godot.Vector3 offset = chunkOffset ?? Godot.Vector3.Zero;
        var offsetX = Vector256.Create(offset.X);
        var offsetY = Vector256.Create(offset.Y);
        var offsetZ = Vector256.Create(offset.Z);

        uint i = 0;
        for (; i + width <= (uint)numCells; i += width)
        {
            Vector<uint> indices = Vector<uint>.Indices + new Vector<uint>(i); // Indices for the current clump of values
            Vector<uint> xCoords = indices.Mod(numCellsInOneDimensionVector);
            Vector<uint> yCoords = (indices / numCellsInOneDimensionVector).Mod(numCellsInOneDimensionVector);
            Vector<uint> zCoords = indices / (numCellsInOneDimensionVector * numCellsInOneDimensionVector);

            Vector<uint> tempX = xCoords * lodVector;
            Vector<uint> tempY = yCoords * lodVector;
            Vector<uint> tempZ = zCoords * lodVector;

            // Initialize current vertices
            currentVerticesX[0] = tempX;
            currentVerticesX[1] = tempX;
            currentVerticesX[2] = tempX + lodVector;
            currentVerticesX[3] = tempX + lodVector;
            currentVerticesX[4] = tempX;
            currentVerticesX[5] = tempX;
            currentVerticesX[6] = tempX + lodVector;
            currentVerticesX[7] = tempX + lodVector;

            currentVerticesY[0] = tempY;
            currentVerticesY[1] = tempY + lodVector;
            currentVerticesY[2] = tempY + lodVector;
            currentVerticesY[3] = tempY;
            currentVerticesY[4] = tempY;
            currentVerticesY[5] = tempY + lodVector;
            currentVerticesY[6] = tempY + lodVector;
            currentVerticesY[7] = tempY;

            currentVerticesZ[0] = tempZ;
            currentVerticesZ[1] = tempZ;
            currentVerticesZ[2] = tempZ;
            currentVerticesZ[3] = tempZ;
            currentVerticesZ[4] = tempZ + lodVector;
            currentVerticesZ[5] = tempZ + lodVector;
            currentVerticesZ[6] = tempZ + lodVector;
            currentVerticesZ[7] = tempZ + lodVector;

            Vector<uint> coords0 = xCoords + yCoords * adjustedSize + zCoords * adjustedSize * adjustedSize;
            Vector<uint> coords1 = xCoords + (yCoords + Vector<uint>.One) * adjustedSize + zCoords * adjustedSize * adjustedSize;
            Vector<uint> coords2 = (xCoords + Vector<uint>.One) + (yCoords + Vector<uint>.One) * adjustedSize + zCoords * adjustedSize * adjustedSize;
            Vector<uint> coords3 = (xCoords + Vector<uint>.One) + yCoords * adjustedSize + zCoords * adjustedSize * adjustedSize;
            Vector<uint> coords4 = xCoords + yCoords * adjustedSize + (zCoords + Vector<uint>.One) * adjustedSize * adjustedSize;
            Vector<uint> coords5 = xCoords + (yCoords + Vector<uint>.One) * adjustedSize + (zCoords  + Vector<uint>.One) * adjustedSize * adjustedSize;
            Vector<uint> coords6 = (xCoords + Vector<uint>.One) + (yCoords + Vector<uint>.One) * adjustedSize + (zCoords + Vector<uint>.One) * adjustedSize * adjustedSize;
            Vector<uint> coords7 = (xCoords + Vector<uint>.One) + yCoords * adjustedSize + (zCoords + Vector<uint>.One) * adjustedSize * adjustedSize;

            // Map the values of the corners to vectors
            for (uint j = 0; j < (uint)Vector<uint>.Count; j++)
            {
                currentFloatsW[(int)j] = sdf[coords0[(int)j]];
                currentFloatsW[(int)(1u * width + j)] = sdf[coords1[(int)j]];
                currentFloatsW[(int)(2u * width + j)] = sdf[coords2[(int)j]];
                currentFloatsW[(int)(3u * width + j)] = sdf[coords3[(int)j]];
                currentFloatsW[(int)(4u * width + j)] = sdf[coords4[(int)j]];
                currentFloatsW[(int)(5u * width + j)] = sdf[coords5[(int)j]];
                currentFloatsW[(int)(6u * width + j)] = sdf[coords6[(int)j]];
                currentFloatsW[(int)(7u * width + j)] = sdf[coords7[(int)j]];
            }

            Vector<uint> edgeIndex = Vector<uint>.Zero;
            for (int j = 7; j >= 0; j--)
            {
                Vector<int> conditional = Vector.GreaterThanOrEqual(currentVerticesW[(int)j], Vector<float>.Zero);
                Vector<uint> vertexValue = Vector.ConditionalSelect(Vector.AsVectorUInt32(conditional), Vector<uint>.One, Vector<uint>.Zero);

                edgeIndex = Vector.BitwiseOr(edgeIndex, vertexValue);
                edgeIndex = Vector.ShiftLeft(edgeIndex, 1);
            }
            edgeIndex = Vector.ShiftRightLogical(edgeIndex, 1);

            for (int j = 0; j < Vector<uint>.Count; j++)
            {
                edgeCutValues[j] = (uint)LookupTables.LookupTablesData[EDGE_TABLE_INDEX + edgeIndex[j]];
            }

            Vector<uint> edgeCut = new Vector<uint>(edgeCutValues);

            for (int lane = 0; lane < Vector<uint>.Count; lane++)
            {
                if (edgeCut[lane] == 0)
                {
                    continue;
                }

                uint caseIndex = edgeIndex[lane];

                // Pull this cell's 8 corners out of the batch (SoA, index = corner)
                for (int corner = 0; corner < 8; corner++)
                {
                    cornerXScratch[corner] = currentVerticesX[corner][lane];
                    cornerYScratch[corner] = currentVerticesY[corner][lane];
                    cornerZScratch[corner] = currentVerticesZ[corner][lane];
                    cornerValueScratch[corner] = currentVerticesW[corner][lane];
                }

                var cornersX = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(cornerXScratch));
                var cornersY = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(cornerYScratch));
                var cornersZ = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(cornerZScratch));
                var cornerValues = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(cornerValueScratch));

                // Loop 1: interpolate all 12 edges (edges 0-7, then 8-11)
                Interpolate(cornersX, cornersY, cornersZ, cornerValues,
                    EdgeStartCornersLow, EdgeEndCornersLow,
                    offsetX, offsetY, offsetZ,
                    edgeVertexX, edgeVertexY, edgeVertexZ, firstEdge: 0);
                Interpolate(cornersX, cornersY, cornersZ, cornerValues,
                    EdgeStartCornersHigh, EdgeEndCornersHigh,
                    offsetX, offsetY, offsetZ,
                    edgeVertexX, edgeVertexY, edgeVertexZ, firstEdge: 8);

                // Loop 2: emit triangles (scalar; edge vertices already include the offset)
                int triangleCount = LookupTables.LookupTablesData[NUM_TRI_INDEX + caseIndex];
                for (int triangle = 0; triangle < triangleCount; triangle++)
                {
                    int triangleBase = (int)(TRIANGLE_LOOKUP_INDEX + caseIndex * 16 + (uint)(triangle * 3));
                    int edgeForVertex0 = LookupTables.LookupTablesData[triangleBase + 2];
                    int edgeForVertex1 = LookupTables.LookupTablesData[triangleBase + 1];
                    int edgeForVertex2 = LookupTables.LookupTablesData[triangleBase];

                    triangles.Add(new MarchingCubesTriangle(
                        new Godot.Vector3(edgeVertexX[edgeForVertex0], edgeVertexY[edgeForVertex0], edgeVertexZ[edgeForVertex0]),
                        new Godot.Vector3(edgeVertexX[edgeForVertex1], edgeVertexY[edgeForVertex1], edgeVertexZ[edgeForVertex1]),
                        new Godot.Vector3(edgeVertexX[edgeForVertex2], edgeVertexY[edgeForVertex2], edgeVertexZ[edgeForVertex2])));
                }
            }
        }

        // Handle the tail
        for (; i < numCells; i++)
        {
            uint x = i % numCellsInOneDim;
            uint y = (i / numCellsInOneDim) % numCellsInOneDim;
            uint z = i / (numCellsInOneDim * numCellsInOneDim);

            uint tempX = x * lod;
            uint tempY = y * lod;
            uint tempZ = z * lod;

            Godot.Vector4[] currentVertices = new Godot.Vector4[8]
            {
                new Godot.Vector4(tempX, tempY, tempZ, sdf[x + y * adjustedSize + z * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX, tempY + lod, tempZ, sdf[x + (y + 1) * adjustedSize + z * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX + lod, tempY + lod, tempZ, sdf[(x + 1) + (y + 1) * adjustedSize + z * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX + lod, tempY, tempZ, sdf[(x + 1) + y * adjustedSize + z * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX, tempY, tempZ + lod, sdf[x + y * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX, tempY + lod, tempZ + lod, sdf[x + (y + 1) * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX + lod, tempY + lod, tempZ + lod, sdf[(x + 1) + (y + 1) * adjustedSize + (z + 1) * adjustedSize * adjustedSize]),
                new Godot.Vector4(tempX + lod, tempY, tempZ + lod, sdf[(x + 1) + y * adjustedSize + (z + 1) * adjustedSize * adjustedSize])
            };

            uint edgeIndex = 0;
            uint edgeCut = 0;
            Godot.Vector3[] triangleVertices = new Godot.Vector3[12];

            for (int j = 7; j >= 0; j--)
            {
                uint vertexValue = currentVertices[j].W >= 0.0f ? 1u : 0u;
                edgeIndex |= vertexValue;
                edgeIndex <<= 1;
            }
            edgeIndex >>= 1;
            edgeCut = (uint)LookupTables.LookupTablesData[EDGE_TABLE_INDEX + edgeIndex];

            if (edgeCut == 0)
            {
                continue;
            }

            for (int j = 0; j < 12; j++)
            {
                uint firstVoxelIndex = (uint)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + j * 2];
                uint secondVoxelIndex = (uint)LookupTables.LookupTablesData[EDGE_TO_VERTICES_INDEX + j * 2 + 1];
                Godot.Vector4 v0 = currentVertices[firstVoxelIndex];
                Godot.Vector4 v1 = currentVertices[secondVoxelIndex];
                float t = v0.W / (v0.W - v1.W);

                Godot.Vector4 interpolatedVertex = v0.Lerp(v1, t);
                triangleVertices[j] = new Godot.Vector3(interpolatedVertex.X, interpolatedVertex.Y, interpolatedVertex.Z);
            }

            for (int j = 0; j < LookupTables.LookupTablesData[NUM_TRI_INDEX + edgeIndex]; j++)
            {
                int index0 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + j * 3 + 2];
                int index1 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + j * 3 + 1];
                int index2 = LookupTables.LookupTablesData[TRIANGLE_LOOKUP_INDEX + edgeIndex * 16 + j * 3];

                Godot.Vector3 vertex0 = triangleVertices[index0] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);
                Godot.Vector3 vertex1 = triangleVertices[index1] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);
                Godot.Vector3 vertex2 = triangleVertices[index2] + (chunkOffset == null ? Godot.Vector3.Zero : chunkOffset.Value);

                triangles.Add(new MarchingCubesTriangle(vertex0, vertex1, vertex2));
            }
        }


        MarchingCubesTriangle[] triangleArray = triangles.ToArray();
        Godot.Vector3[] output = MemoryMarshal.Cast<MarchingCubesTriangle, Godot.Vector3>(triangleArray.AsSpan()).ToArray();

        return output;
    }

    private void Interpolate(Vector256<float> cornersX, Vector256<float> cornersY, Vector256<float> cornersZ,
        Vector256<float> cornerValues,
        Vector256<int> edgeStartCorners, Vector256<int> edgeEndCorners,
        Vector256<float> offsetX, Vector256<float> offsetY, Vector256<float> offsetZ,
        Span<float> edgeVertexX, Span<float> edgeVertexY, Span<float> edgeVertexZ,
        int firstEdge)
    {
        // Gather the SDF value at both ends of each edge (lane = edge)
        var startValue = Vector256.Shuffle(cornerValues, edgeStartCorners);
        var endValue = Vector256.Shuffle(cornerValues, edgeEndCorners);
        var interpolationFactor = startValue / (startValue - endValue);

        var startX = Vector256.Shuffle(cornersX, edgeStartCorners);
        var endX = Vector256.Shuffle(cornersX, edgeEndCorners);
        var startY = Vector256.Shuffle(cornersY, edgeStartCorners);
        var endY = Vector256.Shuffle(cornersY, edgeEndCorners);
        var startZ = Vector256.Shuffle(cornersZ, edgeStartCorners);
        var endZ = Vector256.Shuffle(cornersZ, edgeEndCorners);

        // Lerp: start + (end - start) * factor, then + offset (same order as the original)
        (startX + (endX - startX) * interpolationFactor + offsetX).CopyTo(edgeVertexX.Slice(firstEdge));
        (startY + (endY - startY) * interpolationFactor + offsetY).CopyTo(edgeVertexY.Slice(firstEdge));
        (startZ + (endZ - startZ) * interpolationFactor + offsetZ).CopyTo(edgeVertexZ.Slice(firstEdge));
    }

}
