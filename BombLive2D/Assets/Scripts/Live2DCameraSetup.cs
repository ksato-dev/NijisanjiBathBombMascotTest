using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Live2D モデル表示用にカメラを自動調整する。
/// マウスドラッグでカメラを平行移動できる。
/// Main Camera にアタッチして使用する。
/// </summary>
public class Live2DCameraSetup : MonoBehaviour
{
    [Tooltip("対象の Live2D モデルの Transform")]
    public Transform target;

    [Tooltip("Orthographic カメラのサイズ（小さいほどモデルが大きく見える）")]
    [SerializeField] private float _orthoSize = 3.0f;

    [Tooltip("カメラの背景色")]
    [SerializeField] private Color _backgroundColor = new Color(0.2f, 0.2f, 0.2f, 1f);

    private Camera _cam;
    private bool _isDragging;
    private Vector3 _dragOrigin;

    private void Start()
    {
        _cam = GetComponent<Camera>();
        if (_cam == null) return;

        _cam.orthographic = true;
        _cam.orthographicSize = _orthoSize;
        _cam.backgroundColor = _backgroundColor;
        _cam.clearFlags = CameraClearFlags.SolidColor;

        if (target != null)
        {
            transform.position = new Vector3(
                target.position.x,
                target.position.y,
                -10f
            );
        }
    }

    private void Update()
    {
        if (_cam == null) return;

        var mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.leftButton.wasPressedThisFrame)
        {
            _isDragging = true;
            _dragOrigin = _cam.ScreenToWorldPoint(mouse.position.ReadValue());
        }

        if (mouse.leftButton.wasReleasedThisFrame)
        {
            _isDragging = false;
        }

        if (_isDragging)
        {
            Vector3 currentPos = _cam.ScreenToWorldPoint(mouse.position.ReadValue());
            Vector3 diff = _dragOrigin - currentPos;
            transform.position += new Vector3(diff.x, diff.y, 0f);
        }
    }
}
