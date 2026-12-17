using UnityEngine;
using UnityEngine.UI;

/*
 * File: UI_CanvasFit.cs
 * Desc : CanvasScaler(ScaleWithScreenSize)의 Match 값을 화면 비율에 맞춰 자동 조정한다.
 *        - 화면이 기준 비율보다 좁으면 폭 기준(0), 같거나 넓으면 높이 기준(1)
 *        - 디자인한 화면 전체가 항상 잘리지 않고 보이게 된다. (남는 쪽은 여백)
 *        - 해상도/창 크기가 바뀌면 자동으로 다시 계산한다.
 *        UIManager.SetCanvas(팝업/씬 UI), Tooltip/Guide 루트, UI_ContainerWindow가 붙여 준다.
 */
[DisallowMultipleComponent]
public class UI_CanvasFit : MonoBehaviour
{
    CanvasScaler _scaler;
    int _w, _h;

    void OnEnable()
    {
        _scaler = GetComponent<CanvasScaler>();
        Apply();
    }

    void Update()
    {
        if (Screen.width != _w || Screen.height != _h) Apply();
    }

    void Apply()
    {
        _w = Screen.width;
        _h = Screen.height;

        if (_scaler == null || _h <= 0) return;
        if (_scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return;

        Vector2 r = _scaler.referenceResolution;
        if (r.x <= 0f || r.y <= 0f) return;

        _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        _scaler.matchWidthOrHeight = ((float)_w / _h) >= (r.x / r.y) ? 1f : 0f;
    }
}