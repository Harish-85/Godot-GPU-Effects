using System;
using System.Runtime.InteropServices;
using Godot;

namespace GpuTest.RayTracer;

[StructLayout(LayoutKind.Sequential)]
public struct SphereData {
	public Vector3 Position;
	public float Radius;
	public Vector3 color;
	public float roughness;
}

public partial class RayTracer : Node
{
	
	
	[Export] RDShaderFile _shaderFile;
	
	RenderingDevice _renderingDevice;
	RDShaderSpirV _shaderSpirV;
	Rid _shader;
	Rid _computePipeline;
	Rid _texture;
	
	const uint WIDTH = 1920;
	const uint HEIGHT = 1080;
		
	
	// Called when the node enters the scene tree for the first time.
	public override void _Ready() {
		_renderingDevice = RenderingServer.GetRenderingDevice();
		_shaderSpirV = _shaderFile.GetSpirV();
		_shader = _renderingDevice.ShaderCreateFromSpirV( _shaderSpirV);
		_computePipeline = _renderingDevice.ComputePipelineCreate(_shader);

		var textureFormat = new RDTextureFormat
		{
			Format = RenderingDevice.DataFormat.R32G32B32A32Sfloat,
			Width = WIDTH,
			Height = HEIGHT,
			UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit |
			            RenderingDevice.TextureUsageBits.CanUpdateBit | RenderingDevice.TextureUsageBits.CanCopyFromBit
		};
		
		//gpu side texture
		_texture = _renderingDevice.TextureCreate(textureFormat, new RDTextureView());
		
		
		SphereData[] sphereData = new SphereData[1];
		sphereData[0] = new SphereData
		{
			Position = new Vector3(0, 0, 0),
			Radius = 0.5f
		};

		var inputBytes = new byte[sphereData.Length * sizeof(float) * 4];
		Buffer.BlockCopy( sphereData, 0, inputBytes, 0, inputBytes.Length);
		
		
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
	}

	
}