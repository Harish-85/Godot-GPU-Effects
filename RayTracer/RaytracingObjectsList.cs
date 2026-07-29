using System.Collections.Generic;

namespace GpuTest.RayTracer;

public static class RaytracingObjectsList {
    static List<RaytracedSphere> _raytracedSpheres;
    
    static RaytracingObjectsList() {
        _raytracedSpheres = new List<RaytracedSphere>();
    }

    public static void AddSphereToList(RaytracedSphere sphere) {
        _raytracedSpheres.Add( sphere );
    }

    public static void RemoveSphereFromList(RaytracedSphere sphere) {
        _raytracedSpheres.Remove( sphere );
    }

    public static List<RaytracedSphere> GetRaytracedSpheres() => _raytracedSpheres;

    public static SphereData[] GetRaytracedSpheresData() {
        SphereData[] sphereDatas = new SphereData[_raytracedSpheres.Count];

        for (int i = 0; i < _raytracedSpheres.Count; i++) {
            sphereDatas[i] = _raytracedSpheres[i].GetSphereData();
        }
        return sphereDatas;
    }
}
