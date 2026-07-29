#[compute]
#version 450

layout(local_size_x =8, local_size_y =8,local_size_z =1 ) in;

layout(set =0,binding=0,rgba16f) uniform image2D color_image;
layout(set =0, binding =1, std140) uniform  CameraData{
    mat4 invViewProj;
    vec3 origin;
} camData;


struct Sphere{
    vec3 position;
    float radius;
    vec3 color;
    float roughness;
};

struct Ray{
    vec3 origin;
    vec3 dir;
};

struct RayHit{
    vec3 hitPoint;
    vec3 normal;
    double t;
    Sphere hitSphere;
};

layout(set =0, binding =2,std430) buffer SphereData{
    uint arraySize;
    Sphere[] spheres;
}world;

layout(push_constant, std430) uniform Params{
    vec2 raster_size;
    uint frameCount; 
    uint nothing;
} params;

uint pcg_hash(uint input_seed) {
    uint state = input_seed * 747796405u + 2891336453u;
    uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
    return (word >> 22u) ^ word;
}

// Returns a float between 0.0 and 1.0
float RandomFloat(vec2 st) {
    uint seed = uint(st.x) ^ uint(st.y);
    uint hash = pcg_hash(seed);
    return float(hash) / 4294967295.0; // Divide by max uint
}


Ray CreateCameraRay(vec2 uv,vec2 randomness,float seed){
    float randomX = RandomFloat(uv*5000+vec2(params.frameCount + seed)) * randomness.x;
    float randomY = RandomFloat(uv*5000+vec2(params.frameCount + 12.23 + seed)) * randomness.y;
    
    vec4 ndc = vec4(uv * 2 - 1.0,1.0,1.0) + vec4(randomX,randomY,0,0);
    

    vec4 worldTarget = camData.invViewProj * ndc;
    worldTarget.xyz /= worldTarget.w;
    
    
    
    Ray ray ;
    ray.origin = camData.origin;
    ray.dir = worldTarget.xyz - camData.origin;
    ray.dir = normalize(ray.dir);
    return ray;
}

bool CheckHit(Sphere sphere,Ray ray ,out RayHit hit){
    vec3 oc = sphere.position - ray.origin;
    float a = dot(ray.dir,ray.dir);
    float h = dot(ray.dir,oc);
    float c = dot(oc,oc) - (sphere.radius * sphere.radius);
    
    float discriminant = h*h - a*c;
    
    if(discriminant <0) return false;
    
    float sqrtd = sqrt(discriminant);
    
    float root = (h-sqrtd) /a;
    
    if(root < 0.001 || root > 999999.9){
        root = (h+sqrtd)/a;
        if(root < 0.001 || root > 99999.9){
            return false;
        }
    }
    
    hit.t = root;
    hit.hitPoint = ray.origin + ray.dir * root;
    hit.normal = (hit.hitPoint - sphere.position) / sphere.radius;
    hit.hitSphere = sphere;
    return true;
}


struct Light{
    vec3 position; 
    vec3 color;
    float intensity;
};

bool ShadowCheck(RayHit hit,Light lSource){
    
    vec3 lightDir = lSource.position - hit.hitPoint;
    float distToLight = length(lightDir);
    lightDir = normalize(lightDir);

    Ray shadowRay ;
    shadowRay.origin = hit.hitPoint + hit.normal * 0.001;
    shadowRay.dir = lightDir;

    
    // Find the closest intersection
    for (int i = 0; i < world.arraySize; i++) {
        Sphere sphere = world.spheres[i];
        RayHit res;
        if (CheckHit(sphere, shadowRay, res)) {
            return true;
        }
    }
    return false;
}

/*
vec3 GetCosineWeightedReflectedRay(vec3 normal, int rngState){
    float r1 = RandomFloat(vec2(rngState,rngState));
    float r2 = RandomFloat(vec2(rngState+435,rngState+1123));
    
    float phi = 2.0*3.14159265 * r2;
    float sqrtR1 = sqrt(r1);
    
    vec3 localDir;
    localDir.x = cos(phi) * sqrt(1.0 - r1);
    localDir.y = sin(phi) * sqrt (1.0 -r1);
    localDirz = sqrtR1;

    vec3 up = abs(normal.z) < 0.999 ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0);
    vec3 bitangent = cross(normal,tan)

}*/

vec4 RayTrace(Ray initialRay,Light light, int maxDepth) {
    vec4 totalColor = vec4(0.0, 0.0, 0.0, 0.0);
    float throughput = 1.0; // Tracks the * 0.5 multiplier over bounces
    Ray currentRay = initialRay;
    bool hitSky = false;
    
    for (int depth = 0; depth < maxDepth; depth++) {
        RayHit bestHit;
        // Note: double is rarely supported/needed in GLSL; float is safer
        double closestHit = 99999.0;
        bool foundHit = false;

        // Find the closest intersection
        for (int i = 0; i < world.arraySize; i++) {
            
            Sphere sphere = world.spheres[i];
            RayHit res;
            
            if (CheckHit(sphere, currentRay, res)) {
                if (res.t < closestHit) {
                    closestHit = res.t;
                    bestHit = res;
                    foundHit = true;
                }
            }
        }

        // If nothing is hit, accumulate sky color and stop
        if (!foundHit || closestHit > 9999.0) {
            totalColor += vec4(0.03, 0.05, 0.1, 1.0) * throughput;
            hitSky = true;
            break;
        }
        
        
        vec4 sphereColor = vec4(bestHit.hitSphere.color,0.0);
        //light ray
        bool shadowBlocked = ShadowCheck(bestHit,light);
        
        if(!shadowBlocked){
            vec3 lightDir = light.position - bestHit.hitPoint;
            lightDir = normalize(lightDir);
            float lambert = max(0.0, dot(bestHit.normal , lightDir));
            totalColor += sphereColor * throughput * lambert * light.intensity;
        }
        throughput *= 0.3;

        currentRay.origin = bestHit.hitPoint + bestHit.normal * 0.001;
        currentRay.dir = reflect(currentRay.dir, bestHit.normal) ;
    }

    return totalColor;
}

void main(){
    ivec2 texel_coord = ivec2(gl_GlobalInvocationID.xy);
    ivec2 size = ivec2(params.raster_size.x, params.raster_size.y);
    
    if(texel_coord.x>=size.x || texel_coord.y >= size.y){
        return;
    }
    vec2 uv = vec2(float(texel_coord.x) / size.x, float (texel_coord.y)/size.y);
   
    Light l;
    l.position = vec3(10,10,10);
    l.intensity =1.0;
    l.color = vec3(1.0,10,1.0);
    
    vec2 pixelSize = vec2 ( 1.0 / params.raster_size.x, 1.0/params.raster_size.y);
    
    int raysPerPixel = 512;
    vec4 totalColors = vec4(0,0,0,0);
    for(int i = 0; i< raysPerPixel; i++){
        totalColors += RayTrace(CreateCameraRay(uv,pixelSize,i),l, 15);
    }
    
    vec4 color = totalColors/raysPerPixel;
    
    imageStore(color_image,texel_coord,color);
    
}


