using System.Collections.Generic;
using Godot;

namespace MarketMobile.Gameplay;

/// <summary>
/// Camera 2D cho màn trận đấu: hỗ trợ vuốt lướt (pan) có quán tính,
/// zoom nhẹ (chụm 2 ngón trên mobile, cuộn chuột / trackpad trên PC) và tự động khóa biên theo kích thước TileMapLayer.
/// </summary>
public partial class BattleCamera : Camera2D
{
    public enum InitialFocusMode
    {
        LeftCenter,
        MapCenter,
        RightCenter,
        KeepEditorPosition
    }

    [ExportGroup("Map Bounds")]
    [Export] public TileMapLayer TargetTileMap { get; set; }
    [Export] public bool AutoBoundsFromTileMap { get; set; } = true;
    [Export] public Rect2 ManualBounds { get; set; } = new Rect2(0, 0, 1920, 1080);
    [Export] public Vector2 BoundsPadding { get; set; } = Vector2.Zero;

    [ExportGroup("Camera Size & Zoom")]
    [Export(PropertyHint.Range, "0.25,3.0,0.05")] public float FixedZoom { get; set; } = 1.0f;
    [Export] public bool EnableZoom { get; set; } = true;
    [Export(PropertyHint.Range, "0.5,1.5,0.05")] public float MinZoom { get; set; } = 0.80f;
    [Export(PropertyHint.Range, "0.8,2.0,0.05")] public float MaxZoom { get; set; } = 1.28f;
    [Export] public float WheelZoomStep { get; set; } = 0.08f;
    [Export] public float PinchZoomSensitivity { get; set; } = 1.0f;
    [Export] public float ZoomSmoothSpeed { get; set; } = 12.0f;

    [ExportGroup("Initial Position")]
    [Export] public InitialFocusMode StartFocus { get; set; } = InitialFocusMode.LeftCenter;
    [Export] public Node2D InitialFocusTarget { get; set; }

    [ExportGroup("Pan / Swipe")]
    [Export] public float DragSensitivity { get; set; } = 1.0f;
    [Export] public float DragThreshold { get; set; } = 8.0f;
    [Export] public bool LockVerticalAxis { get; set; } = false;
    [Export] public bool EnableInertia { get; set; } = true;
    [Export] public float InertiaDamping { get; set; } = 6.5f;
    [Export] public float MaxInertiaSpeed { get; set; } = 4500.0f;

    private readonly Dictionary<int, Vector2> _activeTouches = new();
    private Rect2 _mapBounds;
    private bool _hasValidBounds;
    private bool _emulateTouchFromMouse;

    private int _panTouchIndex = -1;
    private Vector2 _touchStartPos;
    private bool _isDragging;
    private bool _isMouseFallbackDragging;
    private bool _isPinching;
    private float _pinchPrevDistance;
    private float _targetZoom = 1.0f;
    public bool IsPanLocked { get; set; }
    public double LastManualInteractSec { get; private set; } = -10.0;
    public bool IsUserInteracting => _isDragging || _isMouseFallbackDragging || _isPinching || _activeTouches.Count > 0;

    private void MarkManualInteract()
    {
        LastManualInteractSec = Time.GetTicksMsec() / 1000.0;
    }

    public void CancelActiveDrag()
    {
        _activeTouches.Clear();
        _panTouchIndex = -1;
        _isDragging = false;
        _isMouseFallbackDragging = false;
        _isPinching = false;
        _pinchPrevDistance = 0f;
        _frameDragAccum = Vector2.Zero;
        _velocity = Vector2.Zero;
    }

    private Vector2 _frameDragAccum;
    private Vector2 _velocity;
    private Tween _panTween;
    private float _shakeTimer;
    private float _shakeDuration;
    private float _shakeIntensity;

    public override void _Ready()
    {
        Enabled = true;
        AnchorMode = AnchorModeEnum.DragCenter;

        _emulateTouchFromMouse = ProjectSettings.GetSetting(
            "input_devices/pointing/emulate_touch_from_mouse",
            false
        ).AsBool();

        TargetTileMap ??= GetParent()?.GetNodeOrNull<TileMapLayer>("GroundLayer");

        RefreshBoundsFromTileMap();
        ApplyFixedZoom();
        ApplyInitialFocus();

        if (GetViewport() != null)
        {
            GetViewport().SizeChanged += OnViewportSizeChanged;
        }
    }

    public override void _ExitTree()
    {
        if (GetViewport() != null)
        {
            GetViewport().SizeChanged -= OnViewportSizeChanged;
        }
    }

    public override void _Input(InputEvent @event)
    {
        // Luôn bắt sự kiện nhả tay / nhả chuột kể cả khi thả trên nút HUD để tránh tuyệt đối lỗi kẹt kéo camera!
        if (@event is InputEventScreenTouch touch && !touch.Pressed)
        {
            if (_activeTouches.ContainsKey(touch.Index))
            {
                HandleScreenTouch(touch);
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
        {
            _isMouseFallbackDragging = false;
            if (_emulateTouchFromMouse && (_activeTouches.Count > 0 || _isDragging))
            {
                _activeTouches.Clear();
                _panTouchIndex = -1;
                _isDragging = false;
                _isPinching = false;
                _pinchPrevDistance = 0f;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsPanLocked)
        {
            CancelActiveDrag();
            return;
        }
        switch (@event)
        {
            case InputEventScreenTouch touch:
                HandleScreenTouch(touch);
                break;

            case InputEventScreenDrag drag:
                HandleScreenDrag(drag);
                break;

            case InputEventMagnifyGesture magnify when EnableZoom:
                if (magnify.Factor > 0.01f)
                {
                    MarkManualInteract();
                    SetTargetZoom(_targetZoom * magnify.Factor);
                    GetViewport().SetInputAsHandled();
                }
                break;

            case InputEventMouseButton mouseButton:
                if (EnableZoom && mouseButton.Pressed &&
                    (mouseButton.ButtonIndex == MouseButton.WheelUp || mouseButton.ButtonIndex == MouseButton.WheelDown))
                {
                    MarkManualInteract();
                    float deltaZoom = mouseButton.ButtonIndex == MouseButton.WheelUp ? WheelZoomStep : -WheelZoomStep;
                    SetTargetZoom(_targetZoom + deltaZoom);
                    GetViewport().SetInputAsHandled();
                    break;
                }

                if (!_emulateTouchFromMouse)
                {
                    HandleMouseFallbackButton(mouseButton);
                }
                break;

            case InputEventMouseMotion mouseMotion when !_emulateTouchFromMouse:
                HandleMouseFallbackMotion(mouseMotion);
                break;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        // Tự phục hồi nếu chuột trái đã nhả ra (ví dụ kéo ra ngoài cửa sổ game hoặc bị HUD chặn sự kiện nhả)
        if (_emulateTouchFromMouse && (_activeTouches.Count > 0 || _isDragging || _isPinching) && !Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _activeTouches.Clear();
            _panTouchIndex = -1;
            _isDragging = false;
            _isMouseFallbackDragging = false;
            _isPinching = false;
            _pinchPrevDistance = 0f;
        }

        if (_shakeTimer > 0f)
        {
            _shakeTimer = Mathf.Max(0f, _shakeTimer - dt);
            float ratio = _shakeDuration > 0.001f ? (_shakeTimer / _shakeDuration) : 0f;
            float mag = _shakeIntensity * ratio;
            Vector2 rawOffset = new Vector2((float)GD.RandRange(-mag, mag), (float)GD.RandRange(-mag, mag));
            Offset = ClampPositionToBounds(GlobalPosition + rawOffset) - GlobalPosition;
            if (_shakeTimer <= 0.001f)
            {
                Offset = Vector2.Zero;
            }
        }

        if (EnableZoom)
        {
            float clampedTarget = ClampZoomToAllowedRange(_targetZoom);
            _targetZoom = clampedTarget;
            if (!Mathf.IsEqualApprox(Zoom.X, clampedTarget))
            {
                float nextZoom = Mathf.Lerp(Zoom.X, clampedTarget, Mathf.Clamp(ZoomSmoothSpeed * dt, 0f, 1f));
                if (Mathf.Abs(nextZoom - clampedTarget) < 0.001f)
                {
                    nextZoom = clampedTarget;
                }
                Zoom = new Vector2(nextZoom, nextZoom);
                GlobalPosition = ClampPositionToBounds(GlobalPosition);
            }
        }

        if (_isDragging || _isMouseFallbackDragging)
        {
            Vector2 instantVelocity = _frameDragAccum / dt;
            if (instantVelocity.Length() > MaxInertiaSpeed)
            {
                instantVelocity = instantVelocity.Normalized() * MaxInertiaSpeed;
            }

            _velocity = _velocity.Lerp(instantVelocity, Mathf.Clamp(dt * 18f, 0f, 1f));
            _frameDragAccum = Vector2.Zero;
        }
        else if (!_isPinching && EnableInertia && _velocity.LengthSquared() > 1f)
        {
            Vector2 step = _velocity * dt;
            if (LockVerticalAxis)
            {
                step.Y = 0f;
            }

            Vector2 targetPos = GlobalPosition + step;
            Vector2 clampedPos = ClampPositionToBounds(targetPos);

            if (!Mathf.IsEqualApprox(clampedPos.X, targetPos.X))
            {
                _velocity.X = 0f;
            }

            if (!Mathf.IsEqualApprox(clampedPos.Y, targetPos.Y))
            {
                _velocity.Y = 0f;
            }

            GlobalPosition = clampedPos;
            _velocity = _velocity.Lerp(Vector2.Zero, Mathf.Clamp(InertiaDamping * dt, 0f, 1f));

            if (_velocity.Length() < 15f)
            {
                _velocity = Vector2.Zero;
            }
        }
    }

    /// <summary>
    /// Tính lại biên giới hạn camera từ vùng tile đã vẽ trong TargetTileMap.
    /// Gọi lại hàm này nếu bạn sửa map trong lúc runtime.
    /// </summary>
    public void RefreshBoundsFromTileMap()
    {
        if (AutoBoundsFromTileMap && TargetTileMap != null && TargetTileMap.TileSet != null)
        {
            Rect2I usedRect = TargetTileMap.GetUsedRect();
            if (usedRect.Size.X > 0 && usedRect.Size.Y > 0)
            {
                Vector2I tileSize = TargetTileMap.TileSet.TileSize;
                Vector2 localTopLeft = new Vector2(usedRect.Position.X * tileSize.X, usedRect.Position.Y * tileSize.Y);
                Vector2 localBottomRight = new Vector2(usedRect.End.X * tileSize.X, usedRect.End.Y * tileSize.Y);

                Vector2 globalA = TargetTileMap.ToGlobal(localTopLeft);
                Vector2 globalB = TargetTileMap.ToGlobal(localBottomRight);

                float minX = Mathf.Min(globalA.X, globalB.X) - BoundsPadding.X;
                float minY = Mathf.Min(globalA.Y, globalB.Y) - BoundsPadding.Y;
                float maxX = Mathf.Max(globalA.X, globalB.X) + BoundsPadding.X;
                float maxY = Mathf.Max(globalA.Y, globalB.Y) + BoundsPadding.Y;

                _mapBounds = new Rect2(minX, minY, maxX - minX, maxY - minY);
                _hasValidBounds = _mapBounds.Size.X > 0f && _mapBounds.Size.Y > 0f;
                return;
            }
        }

        _mapBounds = ManualBounds;
        _hasValidBounds = _mapBounds.Size.X > 0f && _mapBounds.Size.Y > 0f;
    }

    /// <summary>
    /// Tính lại biên, zoom và vị trí kẹp sau khi thay đổi TargetTileMap / FixedZoom lúc runtime.
    /// </summary>
    public void ReapplyCameraConfiguration()
    {
        RefreshBoundsFromTileMap();
        ApplyFixedZoom();
        GlobalPosition = ClampPositionToBounds(GlobalPosition);
    }

    /// <summary>
    /// Trả về khung biên hiện tại của map theo tọa độ World.
    /// </summary>
    public Rect2 GetMapBounds() => _mapBounds;

    public float CurrentTargetZoom => _targetZoom;

    public void AdjustZoomBy(float deltaZoom)
    {
        if (!EnableZoom) return;
        SetTargetZoom(_targetZoom + deltaZoom);
    }

    public void SetZoomLevel(float targetZoom)
    {
        if (!EnableZoom) return;
        SetTargetZoom(targetZoom);
    }

    /// <summary>
    /// Rung camera nhẹ độc lập qua Offset (không làm giật thao tác vuốt tay của người chơi).
    /// </summary>
    public void TriggerShake(float intensity = 6.5f, float duration = 0.18f)
    {
        if (intensity <= 0f || duration <= 0f) return;
        _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
        _shakeDuration = Mathf.Max(duration, 0.05f);
        _shakeTimer = Mathf.Max(_shakeTimer, duration);
    }

    /// <summary>
    /// Lướt mượt camera tới một vị trí trên map (ví dụ: về nhà mình, xem nhà địch).
    /// Sẽ tự dừng nếu người chơi chạm tay kéo lại.
    /// </summary>
    public void PanTo(Vector2 worldPosition, float duration = 0.45f, bool markUserAction = true)
    {
        if (markUserAction) MarkManualInteract();
        CancelPanTween();
        _velocity = Vector2.Zero;

        if (LockVerticalAxis)
        {
            worldPosition.Y = GlobalPosition.Y;
        }

        Vector2 target = ClampPositionToBounds(worldPosition);
        if (duration <= 0f)
        {
            GlobalPosition = target;
            return;
        }

        _panTween = CreateTween();
        _panTween.SetTrans(Tween.TransitionType.Cubic);
        _panTween.SetEase(Tween.EaseType.Out);
        _panTween.TweenProperty(this, "global_position", target, duration);
    }

    public void SmoothTrackToward(Vector2 worldPosition, float dt, float smoothSpeed = 2.4f)
    {
        if (IsPanLocked || IsUserInteracting || (_panTween != null && _panTween.IsValid())) return;
        if (LockVerticalAxis) worldPosition.Y = GlobalPosition.Y;
        Vector2 target = ClampPositionToBounds(worldPosition);
        if (GlobalPosition.DistanceSquaredTo(target) < 9f) return;
        GlobalPosition = GlobalPosition.Lerp(target, Mathf.Clamp(dt * smoothSpeed, 0f, 1f));
    }

    /// <summary>
    /// Dịch chuyển tức thì camera tới một vị trí và tự động kẹp trong biên map.
    /// </summary>
    public void SnapTo(Vector2 worldPosition)
    {
        CancelPanTween();
        _velocity = Vector2.Zero;
        GlobalPosition = ClampPositionToBounds(worldPosition);
    }

    private float ClampZoomToAllowedRange(float requestedZoom)
    {
        float minAllowed = EnableZoom ? Mathf.Max(0.1f, MinZoom) : Mathf.Max(0.1f, FixedZoom);
        float maxAllowed = EnableZoom ? Mathf.Max(minAllowed, MaxZoom) : minAllowed;

        if (_hasValidBounds)
        {
            Vector2 viewSize = GetViewportRect().Size;
            if (viewSize.X > 0f && viewSize.Y > 0f)
            {
                float fitBoundsZoom = Mathf.Max(
                    viewSize.X / _mapBounds.Size.X,
                    viewSize.Y / _mapBounds.Size.Y
                );
                minAllowed = Mathf.Max(minAllowed, fitBoundsZoom);
                maxAllowed = Mathf.Max(maxAllowed, minAllowed);
            }
        }

        return Mathf.Clamp(requestedZoom, minAllowed, maxAllowed);
    }

    private void SetTargetZoom(float nextZoom)
    {
        _targetZoom = ClampZoomToAllowedRange(nextZoom);
    }

    private void ApplyFixedZoom()
    {
        float safeZoom = ClampZoomToAllowedRange(FixedZoom);
        _targetZoom = safeZoom;
        Zoom = new Vector2(safeZoom, safeZoom);
    }

    private void ApplyInitialFocus()
    {
        if (InitialFocusTarget != null)
        {
            GlobalPosition = ClampPositionToBounds(InitialFocusTarget.GlobalPosition);
            return;
        }

        if (!_hasValidBounds || StartFocus == InitialFocusMode.KeepEditorPosition)
        {
            GlobalPosition = ClampPositionToBounds(GlobalPosition);
            return;
        }

        Vector2 center = _mapBounds.GetCenter();
        Vector2 startPos = StartFocus switch
        {
            InitialFocusMode.LeftCenter => new Vector2(_mapBounds.Position.X, center.Y),
            InitialFocusMode.RightCenter => new Vector2(_mapBounds.End.X, center.Y),
            _ => center
        };

        GlobalPosition = ClampPositionToBounds(startPos);
    }

    private float GetCurrentTwoFingerDistance()
    {
        if (_activeTouches.Count < 2) return 0f;
        Vector2 first = Vector2.Zero;
        bool hasFirst = false;
        foreach (var kvp in _activeTouches)
        {
            if (!hasFirst)
            {
                first = kvp.Value;
                hasFirst = true;
            }
            else
            {
                return first.DistanceTo(kvp.Value);
            }
        }
        return 0f;
    }

    private void HandleScreenTouch(InputEventScreenTouch touch)
    {
        if (touch.Pressed)
        {
            CancelPanTween();
            _velocity = Vector2.Zero;
            _frameDragAccum = Vector2.Zero;
            _activeTouches[touch.Index] = touch.Position;

            if (_activeTouches.Count == 1)
            {
                _panTouchIndex = touch.Index;
                _touchStartPos = touch.Position;
                _isDragging = false;
                _isPinching = false;
                _pinchPrevDistance = 0f;
            }
            else if (_activeTouches.Count == 2 && EnableZoom)
            {
                // Chạm 2 ngón: bật zoom nhẹ bằng thao tác chụm / mở ngón tay
                _panTouchIndex = -1;
                _isDragging = false;
                _isPinching = true;
                _pinchPrevDistance = GetCurrentTwoFingerDistance();
            }
            else
            {
                _panTouchIndex = -1;
                _isDragging = false;
                _isPinching = false;
                _pinchPrevDistance = 0f;
            }
        }
        else
        {
            _activeTouches.Remove(touch.Index);

            if (touch.Index == _panTouchIndex)
            {
                _panTouchIndex = -1;
                _isDragging = false;
            }

            if (_activeTouches.Count < 2)
            {
                _isPinching = false;
                _pinchPrevDistance = 0f;
            }

            // Khi nhấc bớt ngón về lại còn 1 ngón, đặt lại mốc kéo để tránh nhảy vị trí
            if (_activeTouches.Count == 1)
            {
                foreach (var kvp in _activeTouches)
                {
                    _panTouchIndex = kvp.Key;
                    _touchStartPos = kvp.Value;
                    _isDragging = false;
                    _velocity = Vector2.Zero;
                    _frameDragAccum = Vector2.Zero;
                    break;
                }
            }
        }
    }

    private void HandleScreenDrag(InputEventScreenDrag drag)
    {
        _activeTouches[drag.Index] = drag.Position;

        if (_activeTouches.Count == 2 && EnableZoom)
        {
            float currDist = GetCurrentTwoFingerDistance();
            if (!_isPinching)
            {
                _isPinching = true;
                _pinchPrevDistance = currDist;
                return;
            }

            if (_pinchPrevDistance > 12f && currDist > 12f)
            {
                MarkManualInteract();
                float ratio = currDist / _pinchPrevDistance;
                float adjusted = Mathf.Lerp(1f, ratio, PinchZoomSensitivity);
                SetTargetZoom(_targetZoom * adjusted);
            }

            _pinchPrevDistance = currDist;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_activeTouches.Count == 1 && _panTouchIndex < 0)
        {
            _panTouchIndex = drag.Index;
            _touchStartPos = drag.Position;
        }

        if (_activeTouches.Count != 1 || drag.Index != _panTouchIndex)
        {
            return;
        }

        if (!_isDragging)
        {
            if (drag.Position.DistanceTo(_touchStartPos) < DragThreshold)
            {
                return;
            }

            _isDragging = true;
            CancelPanTween();
        }

        ApplyPanDelta(drag.Relative);
        GetViewport().SetInputAsHandled();
    }

    private void HandleMouseFallbackButton(InputEventMouseButton mouseButton)
    {
        if (mouseButton.ButtonIndex != MouseButton.Left)
        {
            return;
        }

        if (mouseButton.Pressed)
        {
            CancelPanTween();
            _velocity = Vector2.Zero;
            _frameDragAccum = Vector2.Zero;
            _touchStartPos = mouseButton.Position;
            _isMouseFallbackDragging = false;
        }
        else
        {
            _isMouseFallbackDragging = false;
        }
    }

    private void HandleMouseFallbackMotion(InputEventMouseMotion mouseMotion)
    {
        if ((mouseMotion.ButtonMask & MouseButtonMask.Left) == 0)
        {
            _isMouseFallbackDragging = false;
            return;
        }

        if (!_isMouseFallbackDragging)
        {
            if (mouseMotion.Position.DistanceTo(_touchStartPos) < DragThreshold)
            {
                return;
            }

            _isMouseFallbackDragging = true;
            CancelPanTween();
        }

        ApplyPanDelta(mouseMotion.Relative);
        GetViewport().SetInputAsHandled();
    }

    private void ApplyPanDelta(Vector2 screenRelative)
    {
        MarkManualInteract();
        Vector2 worldDelta = new Vector2(
            -screenRelative.X / Zoom.X * DragSensitivity,
            LockVerticalAxis ? 0f : -screenRelative.Y / Zoom.Y * DragSensitivity
        );

        Vector2 nextPos = ClampPositionToBounds(GlobalPosition + worldDelta);
        Vector2 actualDelta = nextPos - GlobalPosition;

        GlobalPosition = nextPos;
        _frameDragAccum += actualDelta;
    }

    private Vector2 ClampPositionToBounds(Vector2 position)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
        {
            position = GlobalPosition;
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            {
                position = _mapBounds.GetCenter();
            }
        }

        if (!_hasValidBounds)
        {
            return position;
        }

        Vector2 halfView = GetViewportRect().Size * 0.5f / Zoom;

        float minX = _mapBounds.Position.X + halfView.X;
        float maxX = _mapBounds.End.X - halfView.X;
        float clampedX = minX > maxX
            ? (_mapBounds.Position.X + _mapBounds.End.X) * 0.5f
            : Mathf.Clamp(position.X, minX, maxX);

        float minY = _mapBounds.Position.Y + halfView.Y;
        float maxY = _mapBounds.End.Y - halfView.Y;
        float clampedY = minY > maxY
            ? (_mapBounds.Position.Y + _mapBounds.End.Y) * 0.5f
            : Mathf.Clamp(position.Y, minY, maxY);

        return new Vector2(clampedX, clampedY);
    }

    private void OnViewportSizeChanged()
    {
        float safeZoom = ClampZoomToAllowedRange(EnableZoom ? _targetZoom : FixedZoom);
        _targetZoom = safeZoom;
        Zoom = new Vector2(safeZoom, safeZoom);
        GlobalPosition = ClampPositionToBounds(GlobalPosition);
    }

    private void CancelPanTween()
    {
        if (_panTween != null && _panTween.IsValid())
        {
            _panTween.Kill();
        }

        _panTween = null;
    }
}
