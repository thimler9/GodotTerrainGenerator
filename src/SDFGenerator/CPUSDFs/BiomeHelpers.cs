using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using TerrainGeneration.Utilities.Math.Extensions;

namespace TerrainGeneration.Application.SDFGenerator.CPUSDFs;
public static class BiomeHelpers
{

    public static float CalculateProbability(float depthValue, float temperatureValue, float biomeDepth, float biomeDepthSpread, float expectedTemperature, float temperatureSpread)
    {
        // If the biome depth spread is zero, we can treat it as a hard cutoff for the depth value.
        if (biomeDepthSpread.FuzzyEquals(0.0f, 0.001f))
        {
            return depthValue.FuzzyEquals(biomeDepth, 0.001f) ? 1.0f : 0.0f;
        }

        // If the biome depth spread is zero, we can treat it as a hard cutoff for the depth value.
        if (temperatureSpread.FuzzyEquals(0.0f, 0.001f))
        {
            return temperatureValue.FuzzyEquals(expectedTemperature, 0.001f) ? 1.0f : 0.0f;
        }

        float depthDifference = depthValue - biomeDepth;
        float depthExponent = -(depthDifference * depthDifference) / (biomeDepthSpread * biomeDepthSpread);

        float temperatureDifference = temperatureValue - expectedTemperature;
        float temperatureExponent = -(temperatureDifference * temperatureDifference) / (temperatureSpread * temperatureSpread);

        return Mathf.Exp(depthExponent) * Mathf.Exp(temperatureExponent);
    }

    public static Vector<float> CalculateProbability(Vector<float> depthValues, Vector<float> temperatureValues, float biomeDepth, float biomeDepthSpread, float expectedTemperature, float temperatureSpread)
    {
        // If the biome depth spread is zero, we can treat it as a hard cutoff for the depth value.
        if (biomeDepthSpread.FuzzyEquals(0.0f, 0.001f))
        {
            var depthValueMask = depthValues.FuzzyEquals(new Vector<float>(biomeDepth), 0.001f);
            return Vector.ConditionalSelect(depthValueMask, new Vector<float>(1.0f), new Vector<float>(0.0f));
        }

        // If the biome depth spread is zero, we can treat it as a hard cutoff for the depth value.
        if (temperatureSpread.FuzzyEquals(0.0f, 0.001f))
        {
            var temperatureValuesMask = temperatureValues.FuzzyEquals(new Vector<float>(expectedTemperature), 0.001f);
            return Vector.ConditionalSelect(temperatureValuesMask, new Vector<float>(1.0f), new Vector<float>(0.0f));
        }

        Vector<float> depthDifference = depthValues - new Vector<float>(biomeDepth);
        Vector<float> depthExponent = -(depthDifference * depthDifference) / (new Vector<float>(biomeDepthSpread * biomeDepthSpread));

        Vector<float> temperatureDifference = temperatureValues - new Vector<float>(expectedTemperature);
        Vector<float> temperatureExponent = -(temperatureDifference * temperatureDifference) / (new Vector<float>(temperatureSpread * temperatureSpread));

        return Vector.Exp(depthExponent) * Vector.Exp(temperatureExponent);
    }
}
