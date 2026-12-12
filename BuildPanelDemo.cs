using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class BuildPanelDemo
{
    const string LEFT =
"<b>GERAK</b>\nWASD : jalan\nKlik kiri : noleh\nPanah : putar pandangan\nZ : ukur jarak teleport (charge daya)\nX : teleport / dash\n\n" +
"<b>AMBIL / LEPAS</b>\nE : ambil / lepas benda (tangan kanan)\n<i>in general, the rule not exception</i>\nR : simpan inventory / swap / ambil inventory\n\n" +
"<b>AKSI LAIN</b>\nV : lap / bersihkan kacamata\nC : checkpoint\nT : pasang satu ujung lanyard (lantai & FBH, wajib sudah pakai FBH)\nY : pasang sumber di FBH";

    const string RIGHT =
"<b>LEPAS APD</b>\n1 : lepas kacamata\n2 : lepas masker\n3 : lepas helm\n4 : lepas earplug\n5 : lepas sarung tangan\n6 : copot sepatu\n7 : lepas pouch\n8 : lepas full body harness\n\n<b>=</b> : buka / tutup panel";

    [MenuItem("Tools/Build Panel Demo")]
    static void Build()
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor"; floor.transform.localScale = new Vector3(3, 1, 3);

        var player = new GameObject("Player");
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f; cc.center = new Vector3(0, 0.9f, 0);
        var cam = Camera.main != null ? Camera.main : new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
        cam.tag = "MainCamera";
        cam.transform.SetParent(player.transform, false);
        cam.transform.localPosition = new Vector3(0, 1.6f, 0);
        cam.transform.localRotation = Quaternion.identity;
        var pc = player.AddComponent<PlayerController>();
        pc.cam = cam.transform;

        var arm = new GameObject("LeftArm");
        arm.transform.SetParent(cam.transform, false);
        arm.transform.localPosition = new Vector3(-0.12f, -0.02f, 0.5f);
        arm.transform.localRotation = Quaternion.Euler(-15f, 8f, 0f);

        var armModel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        armModel.name = "ArmModel";
        Object.DestroyImmediate(armModel.GetComponent<Collider>());
        armModel.transform.SetParent(cam.transform, false);
        armModel.transform.localPosition = new Vector3(-0.35f, -0.35f, 0.45f);
        armModel.transform.localRotation = Quaternion.Euler(-10f, 15f, 0f);
        armModel.transform.localScale = new Vector3(0.08f, 0.08f, 0.5f);

        var panel = new GameObject("ControlsPanel", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        panel.transform.SetParent(arm.transform, false);
        panel.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rt = panel.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(520, 380);
        rt.localScale = Vector3.one * 0.001f;
        rt.localPosition = Vector3.zero;
        rt.localRotation = Quaternion.identity;

        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(panel.transform, false);
        Stretch(bg.GetComponent<RectTransform>(), 0, 0, 1, 1, 0);
        bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.82f);

        var left = MakeText(panel.transform, "ColLeft", LEFT, 0f, 0.5f);
        MakeText(panel.transform, "ColRight", RIGHT, 0.5f, 1f);

        var wp = panel.AddComponent<WristPanel>();
        wp.head = cam.transform;
        wp.smallestText = left;

        Selection.activeGameObject = panel;
        Debug.Log("Panel selesai. Tekan Play, klik Game view, tekan =");
    }

    static TMP_Text MakeText(Transform parent, string name, string text, float x0, float x1)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        Stretch(go.GetComponent<RectTransform>(), x0, 0, x1, 1, 12);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = 16; t.color = Color.white;
        t.alignment = TextAlignmentOptions.TopLeft;
        t.enableWordWrapping = true; t.richText = true;
        return t;
    }

    static void Stretch(RectTransform r, float ax0, float ay0, float ax1, float ay1, float pad)
    {
        r.anchorMin = new Vector2(ax0, ay0); r.anchorMax = new Vector2(ax1, ay1);
        r.offsetMin = new Vector2(pad, pad); r.offsetMax = new Vector2(-pad, -pad);
    }
}