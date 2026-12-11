#ifndef WETZOLD_SAMPLE_LIT_BUILT_IN_INCLUDED
#define WETZOLD_SAMPLE_LIT_BUILT_IN_INCLUDED

#define UNITY_SETUP_BRDF_INPUT MetallicSetup
#define _MainTex _BaseMap
#define _MainTex_ST _BaseMap_ST
#define _Color _BaseColor
#define _Glossiness _Smoothness

// Sample Lit's Built-in materials use a constant emission color and no occlusion map.
#define Emission StandardEmission
#define Occlusion StandardOcclusion
#include "UnityStandardInput.cginc"
#undef Emission
#undef Occlusion

half3 Emission(float2 uv)
{
    return _EmissionColor.rgb;
}

half Occlusion(float2 uv)
{
    return 1;
}

#endif
