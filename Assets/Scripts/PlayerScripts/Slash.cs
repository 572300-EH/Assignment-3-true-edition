 using UnityEngine;
using UnityEngine.VFX;


public class Slash : MonoBehaviour
{
    [SerializeField] private Melee meleescript;
    [SerializeField] VisualEffect SlashVFX;
     public void Animate()
    {
        float size = meleescript.attackrange * 4;
        transform.localScale = new Vector3(size*2, size, size);
        PlayVFX();

    }
    void PlayVFX()
    {
        SlashVFX.Play();
    }
}
