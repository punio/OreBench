// たくさんのトーラスを、点光源と模様付きで描く

cbuffer Camera : register(b0)
{
	row_major float4x4 ViewProjection;
	float4 Eye;
};

struct VertexInput
{
	float3 Position : POSITION;
	float3 Normal : NORMAL;
	float4 Place : PLACE; // xyz: 位置, w: 大きさ
	float4 Look : LOOK; // rgb: 色, w: 回転角
};

struct PixelInput
{
	float4 Screen : SV_Position;
	float3 World : WORLD;
	float3 Local : LOCAL;
	float3 Normal : NORMAL;
	float3 Color : COLOR;
};

float3 Rotate(float3 v, float angle)
{
	float s, c;
	sincos(angle, s, c);
	v = float3(v.x * c + v.z * s, v.y, v.z * c - v.x * s);
	sincos(angle * 0.7, s, c);
	return float3(v.x, v.y * c - v.z * s, v.y * s + v.z * c);
}

PixelInput VertexMain(VertexInput input)
{
	PixelInput output;
	output.Local = input.Position;
	output.World = Rotate(input.Position, input.Look.w) * input.Place.w + input.Place.xyz;
	output.Normal = Rotate(input.Normal, input.Look.w);
	output.Color = input.Look.rgb;
	output.Screen = mul(float4(output.World, 1), ViewProjection);
	return output;
}

float Hash(float3 p)
{
	p = frac(p * 0.3183099 + 0.1);
	p *= 17;
	return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float Noise(float3 p)
{
	float3 i = floor(p);
	float3 f = frac(p);
	f = f * f * (3 - 2 * f);
	return lerp(
		lerp(
			lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
			lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x),
			f.y),
		lerp(
			lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
			lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x),
			f.y),
		f.z);
}

float4 PixelMain(PixelInput input) : SV_Target
{
	// 物体に貼り付いた模様
	float pattern = 0;
	float weight = 0.5;
	float3 p = input.Local * 4 + 20;
	for (int octave = 0; octave < 5; octave++)
	{
		pattern += Noise(p) * weight;
		p *= 2;
		weight *= 0.5;
	}

	float3 normal = normalize(input.Normal);
	float3 view = normalize(Eye.xyz - input.World);
	float3 albedo = input.Color * (0.4 + pattern);
	float3 color = albedo * 0.15;
	for (int i = 0; i < 24; i++)
	{
		float3 light = (float3(Hash(float3(i, 1, 2)), Hash(float3(i, 3, 4)), Hash(float3(i, 5, 6))) - 0.5) * float3(44, 26, 40) + float3(0, 0, 8);
		float3 toLight = light - input.World;
		float distanceSquared = dot(toLight, toLight);
		float3 direction = toLight / sqrt(distanceSquared);
		float diffuse = saturate(dot(normal, direction));
		float specular = pow(saturate(dot(normal, normalize(direction + view))), 40);
		color += (albedo * diffuse + specular * 0.4) * 12 / (12 + distanceSquared);
	}
	return float4(color / (1 + color * 0.5), 1);
}
