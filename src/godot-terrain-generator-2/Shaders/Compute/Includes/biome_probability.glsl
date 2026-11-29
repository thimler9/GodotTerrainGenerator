float biome_depth_probability(float sample_depth, float sample_temperature, float biome_depth, float depth_spread, float expected_temperature, float temperature_spread) {
    if (depth_spread == 0.0) {
        return sample_depth == biome_depth ? 1.0 : 0.0;
    }

    if (temperature_spread == 0.0)
    {
        return sample_temperature == expected_temperature ? 1.0 : 0.0;
    }
    

    float depth_difference = sample_depth - biome_depth;
    float depth_exponent = -(depth_difference * depth_difference) / (depth_spread * depth_spread);

    float temperature_difference = sample_temperature - expected_temperature;
    float temperature_exponent = -(temperature_difference * temperature_difference) / (temperature_spread * temperature_spread);

    float final_exponent = depth_exponent + temperature_exponent;
    return exp(final_exponent);
}
