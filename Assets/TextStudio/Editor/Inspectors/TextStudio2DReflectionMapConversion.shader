Shader "Hidden/Text Studio/HDR Reflection Map Conversion"
{
    Properties { [NoScaleOffset] _Environment("Environment", Cube) = "" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment ConvertEnvironment
            #include "UnityCG.cginc"

            samplerCUBE _Environment;

            float4 ConvertEnvironment(v2f_img input) : SV_Target
            {
                float2 oct = input.uv * 2 - 1;
                float3 direction = float3(oct, 1 - abs(oct.x) - abs(oct.y));
                if (direction.z < 0)
                    direction.xy = (1 - abs(oct.yx)) * float2(oct.x < 0 ? -1 : 1, oct.y < 0 ? -1 : 1);
                return float4(texCUBElod(_Environment, float4(normalize(direction), 0)).rgb, 1);
            }
            ENDCG
        }
    }
}
