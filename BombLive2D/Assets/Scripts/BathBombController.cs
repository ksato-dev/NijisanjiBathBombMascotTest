using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Live2D.Cubism.Core;
using Live2D.Cubism.Rendering;

/// <summary>
/// キーボードで Live2D BathBomb モデルの全パラメータを制御するコンポーネント。
/// 自動アイドルモーション（呼吸・髪揺れ・まばたき・体揺れ）を含む。
/// motion3.json によるモーション再生機能付き（F1〜F5 で切替、F6 で停止）。
/// Live2D モデルの GameObject（またはその子）にアタッチして使用する。
/// </summary>
public class BathBombController : MonoBehaviour
{
    [Header("制御設定")]
    [Tooltip("連続キー入力時の移動速度")]
    [SerializeField] private float _moveSpeed = 3.0f;

    [Tooltip("キーを離した時に中央に戻る速度")]
    [SerializeField] private float _returnSpeed = 5.0f;

    [Tooltip("角度パラメータの移動速度")]
    [SerializeField] private float _angleSpeed = 60.0f;

    [Header("アイドルモーション設定")]
    [Tooltip("呼吸の速度（サイクル/秒）")]
    [SerializeField] private float _breathSpeed = 0.3f;

    [Tooltip("髪揺れの速度")]
    [SerializeField] private float _hairSwaySpeed = 1.2f;

    [Tooltip("髪揺れの振幅")]
    [SerializeField] private float _hairSwayAmplitude = 0.3f;

    [Tooltip("体揺れの速度")]
    [SerializeField] private float _bodySwaySpeed = 0.4f;

    [Tooltip("体揺れの振幅（角度）")]
    [SerializeField] private float _bodySwayAmplitude = 2.0f;

    [Tooltip("自動まばたきの間隔（秒）最小")]
    [SerializeField] private float _blinkIntervalMin = 2.0f;

    [Tooltip("自動まばたきの間隔（秒）最大")]
    [SerializeField] private float _blinkIntervalMax = 6.0f;

    [Tooltip("まばたきの速さ（秒）")]
    [SerializeField] private float _blinkDuration = 0.15f;

    [Header("モーション設定")]
    [Tooltip("各モーションの実際の再生時間（秒）。Cubism Editor の「長さ」に合わせる。0 = motion3.json の値をそのまま使用")]
    [SerializeField] private float[] _motionTargetDurations = { 0f, 0f, 0f, 0f, 0f };

    [Tooltip("各モーションをループさせるか。OFF = 1回再生後に最終フレームで停止")]
    [SerializeField] private bool[] _motionLoop = { true, true, false, false, false };

    [Tooltip("ParamAngleZ の Transform 回転スケール（1.0 = motion3.json そのまま）")]
    [SerializeField] private float _angleZScale = 1.0f;

    private CubismModel _model;
    private CubismRenderController _renderController;
    private bool _initialized;
    private string _errorMessage;

    // --- パラメータ参照 ---
    private CubismParameter _paramEyeBallX;
    private CubismParameter _paramEyeBallY;
    private CubismParameter _paramAngleX;
    private CubismParameter _paramAngleY;
    private CubismParameter _paramAngleZ;
    private CubismParameter _paramEyeLOpen;
    private CubismParameter _paramEyeROpen;
    private CubismParameter _paramEyeLSmile;
    private CubismParameter _paramEyeRSmile;
    private CubismParameter _paramMouthOpenY;
    private CubismParameter _paramMouthForm;
    private CubismParameter _paramCheek;
    private CubismParameter _paramOdoroki;
    private CubismParameter _paramKansei;
    private CubismParameter _paramSyoumetu;
    private CubismParameter _paramBodyAngleX;
    private CubismParameter _paramBodyAngleY;
    private CubismParameter _paramBodyAngleZ;
    private CubismParameter _paramBreath;
    private CubismParameter _paramHairFront;
    private CubismParameter _paramHairSide;
    private CubismParameter _paramHairBack;
    private CubismParameter _paramBrowLY;
    private CubismParameter _paramBrowRY;
    private CubismParameter _paramBrowLAngle;
    private CubismParameter _paramBrowRAngle;
    private CubismParameter _paramBrowLForm;
    private CubismParameter _paramBrowRForm;

    // --- パーツ参照 ---
    private CubismPart _partNormal;   // Part3: 通常
    private CubismPart _partOdoroki;  // Part2: 驚き
    private CubismPart _partKansei;   // Part:  完成

    // --- 連続値の現在値 ---
    private float _eyeBallX;
    private float _eyeBallY;
    private float _angleX;
    private float _angleY;
    private float _angleZ;
    private float _bodyAngleX;
    private float _bodyAngleY;
    private float _bodyAngleZ;

    // --- トグル状態 ---
    private bool _eyesClosed;
    private bool _eyesSmile;
    private bool _cheekOn;
    private int _expressionMode; // 0=通常, 1=驚き, 2=完成
    private float _mouthForm;    // -1 〜 1
    private int _browMode;       // 0=通常, 1=怒り, 2=困り

    // --- アイドルモーション ---
    private bool _idleEnabled = true;
    private float _blinkTimer;
    private float _nextBlinkTime;
    private bool _isBlinking;
    private float _blinkProgress;

    // --- モーション再生 ---
    private Motion3Data[] _motions;
    private static readonly string[] MotionFiles =
    {
        "1tuuzyou.motion3.json",
        "2huzyou.motion3.json",
        "4sessyoku.motion3.json",
        "5kansei.motion3.json",
        "6syoumetu.motion3.json"
    };
    private static readonly string[] MotionNames = { "通常", "浮上", "接触", "完成", "消滅" };
    private int _currentMotionIndex = -1; // -1 = モーション未再生
    private float _motionTime;
    private readonly Dictionary<string, float> _motionValues = new Dictionary<string, float>();
    private Dictionary<string, CubismParameter> _paramCache;
    private Quaternion _baseLocalRotation;
    private float _transformRotZ; // Transform 回転で ParamAngleZ を代替

    private void Start()
    {
        // 自身 → 親の順で CubismModel を探す
        _model = GetComponent<CubismModel>();
        if (_model == null)
            _model = GetComponentInParent<CubismModel>();

        if (_model == null)
        {
            _errorMessage = "CubismModel が見つかりません。Live2D モデルの GameObject にアタッチしてください。";
            Debug.LogError($"[BathBombController] {_errorMessage}");
            return;
        }

        // パラメータ取得
        _paramEyeBallX   = _model.Parameters.FindById("ParamEyeBallX");
        _paramEyeBallY   = _model.Parameters.FindById("ParamEyeBallY");
        _paramAngleX     = _model.Parameters.FindById("ParamAngleX");
        _paramAngleY     = _model.Parameters.FindById("ParamAngleY");
        _paramAngleZ     = _model.Parameters.FindById("ParamAngleZ");
        _paramEyeLOpen   = _model.Parameters.FindById("ParamEyeLOpen");
        _paramEyeROpen   = _model.Parameters.FindById("ParamEyeROpen");
        _paramEyeLSmile  = _model.Parameters.FindById("ParamEyeLSmile");
        _paramEyeRSmile  = _model.Parameters.FindById("ParamEyeRSmile");
        _paramMouthOpenY = _model.Parameters.FindById("ParamMouthOpenY");
        _paramMouthForm  = _model.Parameters.FindById("ParamMouthForm");
        _paramCheek      = _model.Parameters.FindById("ParamCheek");
        _paramOdoroki    = _model.Parameters.FindById("odoroki");
        _paramKansei     = _model.Parameters.FindById("kansei");
        _paramSyoumetu   = _model.Parameters.FindById("syoumetu");
        _paramBodyAngleX = _model.Parameters.FindById("ParamBodyAngleX");
        _paramBodyAngleY = _model.Parameters.FindById("ParamBodyAngleY");
        _paramBodyAngleZ = _model.Parameters.FindById("ParamBodyAngleZ");
        _paramBreath     = _model.Parameters.FindById("ParamBreath");
        _paramHairFront  = _model.Parameters.FindById("ParamHairFront");
        _paramHairSide   = _model.Parameters.FindById("ParamHairSide");
        _paramHairBack   = _model.Parameters.FindById("ParamHairBack");
        _paramBrowLY     = _model.Parameters.FindById("ParamBrowLY");
        _paramBrowRY     = _model.Parameters.FindById("ParamBrowRY");
        _paramBrowLAngle = _model.Parameters.FindById("ParamBrowLAngle");
        _paramBrowRAngle = _model.Parameters.FindById("ParamBrowRAngle");
        _paramBrowLForm  = _model.Parameters.FindById("ParamBrowLForm");
        _paramBrowRForm  = _model.Parameters.FindById("ParamBrowRForm");

        // パーツ取得
        _partNormal  = _model.Parts.FindById("Part3");
        _partOdoroki = _model.Parts.FindById("Part2");
        _partKansei  = _model.Parts.FindById("Part");

        // レンダリング制御（syoumetu パラメータの透明度制御用）
        _renderController = GetComponent<CubismRenderController>();
        if (_renderController == null)
            _renderController = GetComponentInParent<CubismRenderController>();

        // まばたきタイマー初期化
        _nextBlinkTime = Random.Range(_blinkIntervalMin, _blinkIntervalMax);

        // パラメータID→参照のキャッシュ（モーション再生用、FindById で取得した参照と同一）
        _paramCache = new Dictionary<string, CubismParameter>
        {
            { "ParamAngleX",    _paramAngleX },
            { "ParamAngleY",    _paramAngleY },
            { "ParamAngleZ",    _paramAngleZ },
            { "ParamEyeBallX",  _paramEyeBallX },
            { "ParamEyeBallY",  _paramEyeBallY },
            { "ParamMouthForm", _paramMouthForm },
            { "ParamMouthOpenY",_paramMouthOpenY },
            { "ParamCheek",     _paramCheek },
            { "ParamBreath",    _paramBreath },
            { "odoroki",        _paramOdoroki },
            { "kansei",         _paramKansei },
        };

        // モーション読み込み
        LoadMotions();

        // デバッグ: 取得状況
        Debug.Log($"[BathBombController] Model={_model.name}, " +
            $"EyeBallX={_paramEyeBallX != null}, AngleX={_paramAngleX != null}, " +
            $"Body={_paramBodyAngleX != null}, Breath={_paramBreath != null}, " +
            $"HairFront={_paramHairFront != null}, BrowLY={_paramBrowLY != null}, " +
            $"odoroki={_paramOdoroki != null}, kansei={_paramKansei != null}, " +
            $"syoumetu={_paramSyoumetu != null}, " +
            $"Part3={_partNormal != null}, Part2={_partOdoroki != null}, Part={_partKansei != null}, " +
            $"Motions={_motions.Length}");

        _baseLocalRotation = transform.localRotation;
        _initialized = true;
    }

    private void LoadMotions()
    {
        var list = new List<Motion3Data>();
        string motionDir = Path.Combine(Application.streamingAssetsPath, "Motions");

        for (int i = 0; i < MotionFiles.Length; i++)
        {
            string path = Path.Combine(motionDir, MotionFiles[i]);
            if (!File.Exists(path))
            {
                Debug.LogWarning($"[BathBombController] モーションファイルが見つかりません: {path}");
                list.Add(null);
                continue;
            }

            string json = File.ReadAllText(path);
            var data = Motion3Data.Parse(json, MotionNames[i]);
            list.Add(data);
            Debug.Log($"[BathBombController] モーション読み込み: {MotionNames[i]} ({data.Duration}s, カーブ数={data.Curves.Count})");
        }

        _motions = list.ToArray();
    }

    private void LateUpdate()
    {
        if (!_initialized) return;

        var kb = Keyboard.current;
        if (kb == null) return;

        float dt = Time.deltaTime;

        // === モーション切替入力（常に受け付ける） ===
        if (kb.f1Key.wasPressedThisFrame) StartMotion(0);
        if (kb.f2Key.wasPressedThisFrame) StartMotion(1);
        if (kb.f3Key.wasPressedThisFrame) StartMotion(2);
        if (kb.f4Key.wasPressedThisFrame) StartMotion(3);
        if (kb.f5Key.wasPressedThisFrame) StartMotion(4);
        if (kb.f6Key.wasPressedThisFrame) StopMotion();

        bool motionActive = _currentMotionIndex >= 0;

        // === モーション再生中：カーブ値で内部状態を上書き ===
        if (motionActive)
        {
            _motionTime += dt;
            EvaluateMotionValues();

            // モーション値を内部状態に反映
            float v;
            if (_motionValues.TryGetValue("ParamAngleX", out v))    _angleX = v;
            if (_motionValues.TryGetValue("ParamAngleY", out v))    _angleY = v;
            if (_motionValues.TryGetValue("ParamAngleZ", out v))    _angleZ = v;

            if (_motionValues.TryGetValue("ParamEyeBallX", out v))  _eyeBallX = v;
            if (_motionValues.TryGetValue("ParamEyeBallY", out v))  _eyeBallY = v;
            if (_motionValues.TryGetValue("ParamMouthForm", out v)) _mouthForm = v;
            if (_motionValues.TryGetValue("ParamCheek", out v))     _cheekOn = v > 0.5f;

            // ParamAngleZ はモデルにデフォーマーが無いため Transform 回転で代替
            _transformRotZ = _angleZ * _angleZScale;
            _angleZ = 0f;

            // 浮上モーション（index=1）：上下ボビング追加
            _bodyAngleX = 0f;
            _bodyAngleZ = 0f;
            _bodyAngleY = (_currentMotionIndex == 1)
                ? Mathf.Sin(_motionTime * 1.5f * Mathf.PI * 2f) * 8f
                : 0f;

            // 表情パーツ：モーション値に応じて切り替え
            float kanseiVal = 0f, odorokiVal = 0f;
            _motionValues.TryGetValue("kansei", out kanseiVal);
            _motionValues.TryGetValue("odoroki", out odorokiVal);

            if (odorokiVal > 0.5f) _expressionMode = 1;
            else if (kanseiVal > 0.5f) _expressionMode = 2;
            else _expressionMode = 0;

            _eyesClosed = false;
            _eyesSmile = false;
            _browMode = 0;
            _idleEnabled = false;

            // syoumetu → 透明度
            float syoumetuVal;
            if (_motionValues.TryGetValue("syoumetu", out syoumetuVal) && _renderController != null)
                _renderController.Opacity = Mathf.Clamp01(1f - (syoumetuVal - 3f));
        }
        else
        {
            // === 手動制御モード ===
            _transformRotZ = 0f;

            // === トグル入力（wasPressedThisFrame） ===

            // 表情切り替え: 1=通常, 2=驚き, 3=完成
            if (kb.digit1Key.wasPressedThisFrame) _expressionMode = 0;
            if (kb.digit2Key.wasPressedThisFrame) _expressionMode = 1;
            if (kb.digit3Key.wasPressedThisFrame) _expressionMode = 2;

            // 眉プリセット: 4=通常, 5=怒り, 6=困り
            if (kb.digit4Key.wasPressedThisFrame) _browMode = 0;
            if (kb.digit5Key.wasPressedThisFrame) _browMode = 1;
            if (kb.digit6Key.wasPressedThisFrame) _browMode = 2;

            // 目の開閉トグル
            if (kb.zKey.wasPressedThisFrame) _eyesClosed = !_eyesClosed;

            // 笑顔トグル
            if (kb.xKey.wasPressedThisFrame) _eyesSmile = !_eyesSmile;

            // 頬紅トグル
            if (kb.cKey.wasPressedThisFrame) _cheekOn = !_cheekOn;

            // 口の形: F で -1 方向、G で +1 方向（押すたびに 0.5 刻み）
            if (kb.fKey.wasPressedThisFrame) _mouthForm = Mathf.Max(-1f, _mouthForm - 0.5f);
            if (kb.gKey.wasPressedThisFrame) _mouthForm = Mathf.Min(1f, _mouthForm + 0.5f);

            // アイドルモーション ON/OFF
            if (kb.tabKey.wasPressedThisFrame) _idleEnabled = !_idleEnabled;

            // リセット
            if (kb.rKey.wasPressedThisFrame) ResetAll();

            // === 連続入力（isPressed） ===

            // 目玉 X/Y（矢印キー）
            {
                float ix = 0f, iy = 0f;
                if (kb.leftArrowKey.isPressed)  ix -= 1f;
                if (kb.rightArrowKey.isPressed) ix += 1f;
                if (kb.downArrowKey.isPressed)  iy -= 1f;
                if (kb.upArrowKey.isPressed)    iy += 1f;

                _eyeBallX = ApplyAxis(_eyeBallX, ix, _moveSpeed, _returnSpeed, dt);
                _eyeBallY = ApplyAxis(_eyeBallY, iy, _moveSpeed, _returnSpeed, dt);
            }

            // 頭の角度（WASD / QE）
            {
                float ax = 0f, ay = 0f, az = 0f;
                if (kb.aKey.isPressed) ax -= 1f;
                if (kb.dKey.isPressed) ax += 1f;
                if (kb.sKey.isPressed) ay -= 1f;
                if (kb.wKey.isPressed) ay += 1f;
                if (kb.qKey.isPressed) az -= 1f;
                if (kb.eKey.isPressed) az += 1f;

                _angleX = ApplyAxis(_angleX, ax, _angleSpeed, _angleSpeed * 2f, dt);
                _angleY = ApplyAxis(_angleY, ay, _angleSpeed, _angleSpeed * 2f, dt);
                _angleZ = ApplyAxis(_angleZ, az, _angleSpeed, _angleSpeed * 2f, dt);
            }

            // 体の角度（IJKL / UO）
            {
                float bx = 0f, by = 0f, bz = 0f;
                if (kb.jKey.isPressed) bx -= 1f;
                if (kb.lKey.isPressed) bx += 1f;
                if (kb.kKey.isPressed) by -= 1f;
                if (kb.iKey.isPressed) by += 1f;
                if (kb.uKey.isPressed) bz -= 1f;
                if (kb.oKey.isPressed) bz += 1f;

                _bodyAngleX = ApplyAxis(_bodyAngleX, bx, _angleSpeed, _angleSpeed * 2f, dt);
                _bodyAngleY = ApplyAxis(_bodyAngleY, by, _angleSpeed, _angleSpeed * 2f, dt);
                _bodyAngleZ = ApplyAxis(_bodyAngleZ, bz, _angleSpeed, _angleSpeed * 2f, dt);
            }
        }

        // === アイドルモーション計算 ===

        float time = Time.time;
        float breathValue = 0f;
        float hairFront = 0f, hairSide = 0f, hairBack = 0f;
        float idleBodySwayX = 0f, idleBodySwayY = 0f;

        if (_idleEnabled)
        {
            // 呼吸（0〜1 のサイン波）
            breathValue = (Mathf.Sin(time * _breathSpeed * Mathf.PI * 2f) + 1f) * 0.5f;

            // 髪揺れ（各パーツで位相をずらす）
            hairFront = Mathf.Sin(time * _hairSwaySpeed * Mathf.PI * 2f) * _hairSwayAmplitude;
            hairSide  = Mathf.Sin(time * _hairSwaySpeed * Mathf.PI * 2f + 1.0f) * _hairSwayAmplitude;
            hairBack  = Mathf.Sin(time * _hairSwaySpeed * Mathf.PI * 2f + 2.0f) * _hairSwayAmplitude;

            // 体の緩やかな揺れ
            idleBodySwayX = Mathf.Sin(time * _bodySwaySpeed * Mathf.PI * 2f) * _bodySwayAmplitude;
            idleBodySwayY = Mathf.Sin(time * _bodySwaySpeed * 0.7f * Mathf.PI * 2f + 0.5f) * _bodySwayAmplitude * 0.5f;
        }

        // === 自動まばたき ===

        float eyeOpenValue = 1f;
        if (_idleEnabled && !_eyesClosed)
        {
            _blinkTimer += dt;
            if (_isBlinking)
            {
                _blinkProgress += dt;
                float half = _blinkDuration * 0.5f;
                if (_blinkProgress < half)
                {
                    // 閉じていく
                    eyeOpenValue = 1f - (_blinkProgress / half);
                }
                else if (_blinkProgress < _blinkDuration)
                {
                    // 開いていく
                    eyeOpenValue = (_blinkProgress - half) / half;
                }
                else
                {
                    // まばたき完了
                    _isBlinking = false;
                    _blinkTimer = 0f;
                    _nextBlinkTime = Random.Range(_blinkIntervalMin, _blinkIntervalMax);
                    eyeOpenValue = 1f;
                }
            }
            else if (_blinkTimer >= _nextBlinkTime)
            {
                _isBlinking = true;
                _blinkProgress = 0f;
            }
        }

        // === パラメータ書き込み（モーション/手動 共通） ===

        // 目玉
        SetParam(_paramEyeBallX, _eyeBallX);
        SetParam(_paramEyeBallY, _eyeBallY);

        // 頭の角度
        SetParam(_paramAngleX, _angleX);
        SetParam(_paramAngleY, _angleY);
        SetParam(_paramAngleZ, _angleZ);

        // 体の角度（手動入力 + アイドル揺れ）
        SetParam(_paramBodyAngleX, _bodyAngleX + idleBodySwayX);
        SetParam(_paramBodyAngleY, _bodyAngleY + idleBodySwayY);
        SetParam(_paramBodyAngleZ, _bodyAngleZ);

        // 目の開閉（手動閉じ優先、それ以外は自動まばたき）
        float finalEyeOpen = _eyesClosed ? 0f : eyeOpenValue;
        SetParam(_paramEyeLOpen, finalEyeOpen);
        SetParam(_paramEyeROpen, finalEyeOpen);

        // 笑顔
        SetParam(_paramEyeLSmile, _eyesSmile ? 1f : 0f);
        SetParam(_paramEyeRSmile, _eyesSmile ? 1f : 0f);

        // 口（Space 長押しで開く）
        SetParam(_paramMouthOpenY, motionActive ? 0f : (kb.spaceKey.isPressed ? 1f : 0f));
        SetParam(_paramMouthForm, _mouthForm);

        // 頬紅
        SetParam(_paramCheek, _cheekOn ? 1f : 0f);

        // 呼吸
        SetParam(_paramBreath, breathValue);

        // 髪揺れ
        SetParam(_paramHairFront, hairFront);
        SetParam(_paramHairSide, hairSide);
        SetParam(_paramHairBack, hairBack);

        // 眉プリセット
        ApplyBrowPreset(_browMode);

        // 表情パーツ切り替え
        SetPartOpacity(_partNormal,  _expressionMode == 0 ? 1f : 0f);
        SetPartOpacity(_partOdoroki, _expressionMode == 1 ? 1f : 0f);
        SetPartOpacity(_partKansei,  _expressionMode == 2 ? 1f : 0f);
        SetParam(_paramOdoroki, _expressionMode == 1 ? 1f : 0f);
        SetParam(_paramKansei,  _expressionMode == 2 ? 1f : 0f);

        // ParamAngleZ を Transform 回転で適用（モデルにデフォーマーが無いため）
        transform.localRotation = _baseLocalRotation * Quaternion.Euler(0f, 0f, _transformRotZ);
    }

    // === モーション再生 ===

    private void StartMotion(int index)
    {
        if (index < 0 || index >= _motions.Length || _motions[index] == null)
        {
            Debug.LogWarning($"[BathBombController] モーション {index} は利用できません");
            return;
        }

        _currentMotionIndex = index;
        _motionTime = 0f;
        Debug.Log($"[BathBombController] モーション開始: {MotionNames[index]}");
    }

    private void StopMotion()
    {
        if (_currentMotionIndex < 0) return;

        Debug.Log($"[BathBombController] モーション停止: {MotionNames[_currentMotionIndex]}");
        _currentMotionIndex = -1;
        _motionTime = 0f;

        // 透明度・回転を元に戻す
        if (_renderController != null)
            _renderController.Opacity = 1f;
        _transformRotZ = 0f;
    }

    /// <summary>
    /// 現在のモーションのカーブ値を _motionValues に評価するだけ。
    /// パラメータ書き込みは LateUpdate の共通コードが行う。
    /// </summary>
    private void EvaluateMotionValues()
    {
        var motion = _motions[_currentMotionIndex];
        _motionValues.Clear();

        // スピード調整：目標 Duration が設定されている場合、時間をスケーリング
        float evalTime = _motionTime;
        float targetDur = (_currentMotionIndex < _motionTargetDurations.Length)
            ? _motionTargetDurations[_currentMotionIndex] : 0f;
        if (targetDur > 0f && motion.Duration > 0f)
            evalTime = _motionTime * (motion.Duration / targetDur);

        // ループ設定
        bool loop = (_currentMotionIndex < _motionLoop.Length)
            ? _motionLoop[_currentMotionIndex] : motion.Loop;

        motion.Evaluate(evalTime, _motionValues, loop);
    }

    private void ApplyBrowPreset(int mode)
    {
        switch (mode)
        {
            case 0: // 通常
                SetParam(_paramBrowLY, 0f);
                SetParam(_paramBrowRY, 0f);
                SetParam(_paramBrowLAngle, 0f);
                SetParam(_paramBrowRAngle, 0f);
                SetParam(_paramBrowLForm, 0f);
                SetParam(_paramBrowRForm, 0f);
                break;
            case 1: // 怒り（眉を下げて内側に寄せる）
                SetParam(_paramBrowLY, -0.5f);
                SetParam(_paramBrowRY, -0.5f);
                SetParam(_paramBrowLAngle, -1f);
                SetParam(_paramBrowRAngle, -1f);
                SetParam(_paramBrowLForm, 0f);
                SetParam(_paramBrowRForm, 0f);
                break;
            case 2: // 困り（眉を上げてハの字に）
                SetParam(_paramBrowLY, 0.5f);
                SetParam(_paramBrowRY, 0.5f);
                SetParam(_paramBrowLAngle, 0.5f);
                SetParam(_paramBrowRAngle, 0.5f);
                SetParam(_paramBrowLForm, 0.5f);
                SetParam(_paramBrowRForm, 0.5f);
                break;
        }
    }

    private void ResetAll()
    {
        _eyeBallX = 0f;
        _eyeBallY = 0f;
        _angleX = 0f;
        _angleY = 0f;
        _angleZ = 0f;
        _bodyAngleX = 0f;
        _bodyAngleY = 0f;
        _bodyAngleZ = 0f;
        _eyesClosed = false;
        _eyesSmile = false;
        _cheekOn = false;
        _mouthForm = 0f;
        _expressionMode = 0;
        _browMode = 0;
        StopMotion();
    }

    private static float ApplyAxis(float current, float input, float moveSpeed, float returnSpeed, float dt)
    {
        if (Mathf.Abs(input) > 0.01f)
            return current + input * moveSpeed * dt;
        return Mathf.MoveTowards(current, 0f, returnSpeed * dt);
    }

    private static void SetParam(CubismParameter param, float value)
    {
        if (param != null)
            param.Value = Mathf.Clamp(value, param.MinimumValue, param.MaximumValue);
    }

    private static void SetPartOpacity(CubismPart part, float opacity)
    {
        if (part != null)
            part.Opacity = opacity;
    }

    // === OSD 表示 ===

    // モーションごとの表示色
    private static readonly string[] MotionColors = { "#00FF80", "#00CCFF", "#FFAA00", "#FF66FF", "#FF4444" };

    private void OnGUI()
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            richText = true
        };
        style.normal.textColor = Color.white;

        float x = 10f;
        float y = 10f;
        float lineH = 24f;

        if (!_initialized)
        {
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(x, y, 600, lineH), $"[BathBombController] ERROR: {_errorMessage}", style);
            return;
        }

        string[] expressionNames = { "通常", "驚き", "完成" };
        string[] browNames = { "通常", "怒り", "困り" };

        // モーション再生中の表示
        string motionStatus;
        if (_currentMotionIndex >= 0)
        {
            string col = MotionColors[_currentMotionIndex];
            float targetDur = (_currentMotionIndex < _motionTargetDurations.Length)
                ? _motionTargetDurations[_currentMotionIndex] : 0f;
            float effectiveDur = (targetDur > 0f) ? targetDur : _motions[_currentMotionIndex].Duration;
            string durInfo = (targetDur > 0f) ? $" <color=#FFFF00>[調整: {effectiveDur:F2}s]</color>" : "";
            bool isLoop = (_currentMotionIndex < _motionLoop.Length)
                ? _motionLoop[_currentMotionIndex] : _motions[_currentMotionIndex].Loop;
            string loopTag = isLoop ? "<color=#88FF88>Loop</color>" : "<color=#FF8888>1回</color>";
            motionStatus = $"<color={col}>再生中: {MotionNames[_currentMotionIndex]}</color> [{loopTag}] ({_motionTime:F1}s){durInfo}";
        }
        else
        {
            motionStatus = "<color=#888888>停止</color>";
        }

        GUI.Label(new Rect(x, y, 900, lineH),
            $"=== BathBomb Controller ===   アイドル [Tab]: {(_idleEnabled ? "ON" : "OFF")}   " +
            $"モーション [F1-F5/F6]: {motionStatus}", style);
        y += lineH;

        if (_currentMotionIndex >= 0)
        {
            // モーション再生中：選択中のモーションをハイライト
            string line = "";
            for (int i = 0; i < MotionNames.Length; i++)
            {
                string label = $"F{i + 1}:{MotionNames[i]}";
                if (i == _currentMotionIndex)
                    label = $"<color={MotionColors[i]}><b>[{label}]</b></color>";
                else
                    label = $"<color=#888888>{label}</color>";
                if (i > 0) line += "  ";
                line += label;
            }
            line += "  F6:停止  R:リセット";
            GUI.Label(new Rect(x, y, 900, lineH), line, style);
            y += lineH;

            // デバッグ: モーション値のリアルタイム表示
            string debugVals = "";
            foreach (var kv in _motionValues)
            {
                if (Mathf.Abs(kv.Value) > 0.01f)
                    debugVals += $"{kv.Key}=<color=#FFFF00>{kv.Value:F1}</color>  ";
            }
            if (debugVals.Length > 0)
                GUI.Label(new Rect(x, y, 900, lineH), debugVals, style);
        }
        else
        {
            // 手動制御時の通常表示
            GUI.Label(new Rect(x, y, 600, lineH),
                $"表情 [1/2/3]: {expressionNames[_expressionMode]}   " +
                $"眉 [4/5/6]: {browNames[_browMode]}   " +
                $"目 [Z]: {(_eyesClosed ? "閉" : "開")}   " +
                $"笑顔 [X]: {(_eyesSmile ? "ON" : "OFF")}   " +
                $"頬紅 [C]: {(_cheekOn ? "ON" : "OFF")}", style);
            y += lineH;
            GUI.Label(new Rect(x, y, 600, lineH),
                $"目玉 [Arrow]: ({_eyeBallX:F2}, {_eyeBallY:F2})   " +
                $"頭角度 [WASD/QE]: ({_angleX:F1}, {_angleY:F1}, {_angleZ:F1})", style);
            y += lineH;
            GUI.Label(new Rect(x, y, 600, lineH),
                $"体角度 [IJKL/UO]: ({_bodyAngleX:F1}, {_bodyAngleY:F1}, {_bodyAngleZ:F1})", style);
            y += lineH;
            GUI.Label(new Rect(x, y, 600, lineH),
                $"口開 [Space]: {(Keyboard.current != null && Keyboard.current.spaceKey.isPressed ? "ON" : "OFF")}   " +
                $"口形 [F/G]: {_mouthForm:F1}   " +
                $"[R] リセット   [F1-F5] モーション", style);
        }
    }
}
