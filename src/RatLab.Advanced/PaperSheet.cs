using UnityEngine;

namespace RatLab.Advanced;

/// <summary>抽出来的一张纸。照抽纸架上露着的那张复制网格和材质，飞出来飘落，落地前就收走。</summary>
internal sealed class PaperSheet : MonoBehaviour
{
    // 朝外飞半米多，一秒内落到垃圾桶上方。待试玩。
    private const float Seconds = .9f, Outward = 1.1f, Lift = .5f, Fall = 2.4f, Spin = 220f;
    private Vector3 _speed, _size;
    private float _age;

    internal static void Fly(Transform rack)
    {
        var slip = rack.Find("Plane.112");
        var sheet = new GameObject("RatLab · 抽出来的纸");
        sheet.transform.SetPositionAndRotation(slip.position, slip.rotation);
        sheet.AddComponent<MeshFilter>().sharedMesh = slip.GetComponent<MeshFilter>().sharedMesh;
        sheet.AddComponent<MeshRenderer>().sharedMaterials = slip.GetComponent<MeshRenderer>().sharedMaterials;
        var flight = sheet.AddComponent<PaperSheet>();
        flight._size = sheet.transform.localScale = slip.lossyScale;
        // 架子的 -X 朝着房间里面。
        flight._speed = -rack.right * Outward + Vector3.up * Lift;
        // 原版捡起纸团的声音。
        Extensions.PlayOneShotWithParameters(FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/Pickup"),
            slip.position, ("Material", (float)ItemMaterial.Paper), ("Weight", (float)ItemWeight.Light));
        Destroy(sheet, Seconds);
    }

    private void Update()
    {
        _age += Time.deltaTime;
        _speed += Vector3.down * (Fall * Time.deltaTime);
        transform.position += _speed * Time.deltaTime;
        transform.Rotate(Vector3.forward, Spin * Time.deltaTime, Space.World);
        // 最后三分之一缩到没有，不会突然消失。
        transform.localScale = _size * Mathf.Clamp01((1 - _age / Seconds) * 3);
    }
}
