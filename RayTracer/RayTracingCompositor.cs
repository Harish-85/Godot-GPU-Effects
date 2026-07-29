using System;
using System.Runtime.InteropServices;
using Godot;
using Vector3 = Godot.Vector3;

namespace GpuTest.RayTracer;

[StructLayout(LayoutKind.Sequential)]
struct ComputeSphereData {
    public int SphereCount;
    public SphereData[] SphereDatas;
}

[GlobalClass] 
public partial class RayTracingCompositor : CompositorEffect {

    RenderingDevice _renderingDevice;
    [Export] EffectCallbackTypeEnum _effectCallbackType;
    [Export] RDShaderFile _computeShaderFile; 
    Rid _computeShader;
    Rid _pipeline;

    Mutex _mutex;
    
    
    public RayTracingCompositor() {
        _effectCallbackType = EffectCallbackTypeEnum.PostTransparent;

        RenderingServer.CallOnRenderThread( Callable.From(Inititialize));
    }

    public override void _Notification(int what) {
        if (what == NotificationPredelete) {
            if (_computeShader.IsValid) {
                _renderingDevice.FreeRid(_computeShader);
            }
        }
    }

    void Inititialize() {
        bool res = InitializeComputeShader();
        if (res) {
            GD.Print("Initialization successful");
        } else {
            GD.Print("initialization failed");
        }
    }
    
    bool InitializeComputeShader() {
        _renderingDevice = RenderingServer.GetRenderingDevice();
        
        if (_renderingDevice == null) {
            Godot.GD.Print("rendering server not initialized");
            return false;
        }
        _computeShaderFile = GD.Load<RDShaderFile>("res://RayTracer/RaytracerCompute.glsl");
        if (_computeShaderFile == null) {
            GD.Print("Compute shader file not initialized");
            return false;
        }
        
        GD.Print("Compiling to spirv");
        RDShaderSpirV spirV = _computeShaderFile.GetSpirV();

        if (spirV.CompileErrorCompute != "") {
            GD.PushWarning("compile error compute error");
            return false;
        }

        GD.Print("Compiling to shader from spirv");
        _computeShader = _renderingDevice.ShaderCreateFromSpirV(spirV);
        GD.Print("creating pipeline");
        _pipeline = _renderingDevice.ComputePipelineCreate(_computeShader);

        return _pipeline.IsValid;

    }
    bool initialized = false;
    public override void _RenderCallback(int effectCallbackType, RenderData renderData) {
        
        if (_renderingDevice == null) {
            GD.Print("rendering device is null");
            return;
        }
        GD.Print("Begining rendering process");
        if (effectCallbackType == (int)EffectCallbackTypeEnum.PostTransparent) {
            RenderSceneBuffersRD renderSceneBuffers = renderData.GetRenderSceneBuffers() as RenderSceneBuffersRD;

            if (renderSceneBuffers!= null) {
                var size = renderSceneBuffers.GetInternalSize();

                if (size.X == 0 || size.Y == 0) {
                    GD.Print("Size is 0, what have you done");
                    return;
                }

                uint xGroups = (uint)(size.X - 1) / 8 + 1;
                uint yGroups = (uint)(size.Y - 1) / 8 + 1;


                float[] pushConstants = [size.X, size.Y, 0, 0];
                byte[] pushConstantsBytes = new byte[pushConstants.Length * 4];
                Buffer.BlockCopy( pushConstants,0,pushConstantsBytes,0,pushConstants.Length * 4);

                //camera data

                Projection viewTransform = new Projection(renderData.GetRenderSceneData().GetCamTransform().Inverse());
                Projection projection = renderData.GetRenderSceneData().GetCamProjection();
                Vector3 cameraPosition = renderData.GetRenderSceneData().GetCamTransform().Origin;
                
                var viewProjMat = projection * viewTransform;
                var invViewProjMat = viewProjMat.Inverse();

                float[] matrixData = new float[16 + 4];
                for (int i = 0; i < 4; i++) {
                    for (int j = 0; j < 4; j++) {
                        matrixData[i * 4 + j] = invViewProjMat[i, j];
                    }
                }
                //add the camera positions
                matrixData[16] = cameraPosition.X;
                matrixData[17] = cameraPosition.Y;
                matrixData[18] = cameraPosition.Z;
                matrixData[19] = 0;//dummy value for padding
                
                
                byte[] invViewProjBytes = new byte[sizeof(float) * matrixData.Length];
                Buffer.BlockCopy( matrixData,0,invViewProjBytes,0,invViewProjBytes.Length);

                Rid invViewProjMatRid = _renderingDevice.UniformBufferCreate((uint)invViewProjBytes.Length, invViewProjBytes);

                var sphereData = RaytracingObjectsList.GetRaytracedSpheresData();
                
                ComputeSphereData computeSphereData = new ComputeSphereData();
                computeSphereData.SphereCount = sphereData.Length;
                computeSphereData.SphereDatas = sphereData;

                
                int elementSize = Marshal.SizeOf<SphereData>();
                int totalSphereDataSize = elementSize * sphereData.Length;

                int totalSphereDataBufferSize = 16 + totalSphereDataSize;
                byte[] sphereDataBytes = new  byte[totalSphereDataBufferSize];
                
                //just the no of elements
                Buffer.BlockCopy( BitConverter.GetBytes(sphereData.Length),0,sphereDataBytes,0,4);

                ReadOnlySpan<SphereData> sphereSpan = sphereData.AsSpan();
                ReadOnlySpan<byte> sphereSpanBytes = MemoryMarshal.AsBytes(sphereSpan);
                sphereSpanBytes.CopyTo(sphereDataBytes.AsSpan(16));
                
                Rid SphereDataComputeBuffer = _renderingDevice.StorageBufferCreate((uint)totalSphereDataBufferSize,sphereDataBytes);
                
                
                uint viewCount = renderSceneBuffers.GetViewCount();

                for (uint i = 0; i < viewCount; i++) {

                    var inputImage = renderSceneBuffers.GetColorLayer(i);

                    RDUniform colorImageUniform =  new RDUniform();
                    colorImageUniform.UniformType = RenderingDevice.UniformType.Image;
                    colorImageUniform.Binding = 0;
                    colorImageUniform.AddId( inputImage);

                    RDUniform invViewProjUniform = new RDUniform();
                    invViewProjUniform.UniformType = RenderingDevice.UniformType.UniformBuffer;
                    invViewProjUniform.Binding = 1;
                    invViewProjUniform.AddId( invViewProjMatRid);
                    
                    RDUniform sphereUniform = new RDUniform();
                    sphereUniform.UniformType = RenderingDevice.UniformType.StorageBuffer;
                    sphereUniform.Binding = 2; 
                    sphereUniform.AddId(SphereDataComputeBuffer);
                    
                    var uniformSet = UniformSetCacheRD.GetCache( _computeShader,0 ,[colorImageUniform,invViewProjUniform,sphereUniform]);
                    
                    
                    
                    var computeList = _renderingDevice.ComputeListBegin();
                    _renderingDevice.ComputeListBindComputePipeline( computeList,_pipeline);
                    _renderingDevice.ComputeListBindUniformSet( computeList,uniformSet ,0);
                    
                    _renderingDevice.ComputeListSetPushConstant( computeList,pushConstantsBytes ,sizeof(float) * 4);
                    _renderingDevice.ComputeListDispatch( computeList,xGroups,yGroups,1);
                    _renderingDevice.ComputeListEnd();
                    GD.Print("Compute shader setup finished");
                }
                
            }
            
            
        }
        
    }
    
    private byte[] GetMatrixBytes(Projection matrix)
    {
        // A Projection struct contains 4 Vectors (X, Y, Z, W), each with 4 floats.
        // Total: 16 floats * 4 bytes = 64 bytes.
        float[] floatArray = new float[]
        {
            matrix.X.X, matrix.X.Y, matrix.X.Z, matrix.X.W,
            matrix.Y.X, matrix.Y.Y, matrix.Y.Z, matrix.Y.W,
            matrix.Z.X, matrix.Z.Y, matrix.Z.Z, matrix.Z.W,
            matrix.W.X, matrix.W.Y, matrix.W.Z, matrix.W.W
        };

        byte[] byteArray = new byte[floatArray.Length * sizeof(float)];
        Buffer.BlockCopy(floatArray, 0, byteArray, 0, byteArray.Length);
        return byteArray;
    }
}
