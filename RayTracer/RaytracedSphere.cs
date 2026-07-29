using Godot;

namespace GpuTest.RayTracer;


[GlobalClass]
public partial class RaytracedSphere :Node3D {
    [Export] float _radius;
    
    [Export] Color _color;
    [Export] float _roughness = 1;
    float bounceAmount = .3f;
    float startY = 0;
    
    float timeOffset = 0;
    public override void _Ready() {
        RaytracingObjectsList.AddSphereToList( this);
        startY = GlobalPosition.Y;
        timeOffset = GD.Randf()*10000.0f;
    }

    public override void _ExitTree() {
        RaytracingObjectsList.RemoveSphereFromList(this);
    }

    public override void _Process(double delta) {
        GlobalPosition = new  Vector3(GlobalPosition.X, startY + Mathf.Sin(((float)Time.Singleton.GetTicksMsec() + timeOffset)/1000.0f), GlobalPosition.Z);
    }

    public SphereData GetSphereData() {
        return new SphereData()
        {
            Position = GlobalPosition,
            Radius = _radius,
            color = new Vector3(_color.R, _color.G, _color.B),
            roughness =  _roughness
            
        };
    } 
}
