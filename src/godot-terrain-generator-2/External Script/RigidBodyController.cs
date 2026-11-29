using Godot;

public partial class RigidBodyController : RigidBody3D
{
    [Export] public Camera3D Camera;
    [Export] public float MoveSpeed = 6.0f;
    [Export] public float JumpVelocity = 6.0f;
    [Export] public float MouseSensitivity = 0.003f;

    [ExportGroup("Scroll Speed")]
    // Each wheel notch multiplies the speed by this (or divides, when scrolling down)
    [Export] public float ScrollStep = 1.15f;
    [Export] public float MinSpeedMultiplier = 0.1f;
    [Export] public float MaxSpeedMultiplier = 20.0f;

    [ExportGroup("Free Cam")]
    [Export] public float FreeCamSpeed = 10.0f;

    // Toggle this in the inspector, or set it from code at runtime
    [Export]
    public bool FreeCamMode
    {
        get => _freeCamMode;
        set
        {
            _freeCamMode = value;
            if (IsInsideTree()) ApplyMode();
        }
    }

    private bool _freeCamMode;
    private float _yaw;
    private float _pitch;
    private bool _looking;
    private float _speedMultiplier = 1.0f;

    private uint _savedLayer;
    private uint _savedMask;
    private float _savedGravityScale;

    public override void _Ready()
    {
        Camera ??= GetNode<Camera3D>("Camera3D");

        LockRotation = true;   // body won't tip over or spin from collisions
        CanSleep = false;      // keeps _IntegrateForces running while idle

        // Needed for the ground check used by jumping
        ContactMonitor = true;
        MaxContactsReported = 4;

        _yaw = Camera.Rotation.Y;
        _pitch = Camera.Rotation.X;

        // Remember the normal physics settings so we can restore them
        _savedLayer = CollisionLayer;
        _savedMask = CollisionMask;
        _savedGravityScale = GravityScale;

        ApplyMode();
    }

    private void ApplyMode()
    {
        if (_freeCamMode)
        {
            // Only save settings if we're currently in normal mode
            if (CollisionLayer != 0 || CollisionMask != 0)
            {
                _savedLayer = CollisionLayer;
                _savedMask = CollisionMask;
            }
            if (GravityScale != 0f)
                _savedGravityScale = GravityScale;

            CollisionLayer = 0;
            CollisionMask = 0;
            GravityScale = 0f;
        }
        else
        {
            CollisionLayer = _savedLayer;
            CollisionMask = _savedMask;
            GravityScale = _savedGravityScale;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                _looking = mb.Pressed;
                Input.MouseMode = _looking
                    ? Input.MouseModeEnum.Captured
                    : Input.MouseModeEnum.Visible;
            }
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp)
            {
                AdjustSpeed(ScrollStep);
            }
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown)
            {
                AdjustSpeed(1f / ScrollStep);
            }
        }
        else if (@event is InputEventMouseMotion mm && _looking)
        {
            _yaw -= mm.Relative.X * MouseSensitivity;
            _pitch -= mm.Relative.Y * MouseSensitivity;
            _pitch = Mathf.Clamp(_pitch, Mathf.DegToRad(-89f), Mathf.DegToRad(89f));

            Camera.Rotation = new Vector3(_pitch, _yaw, 0f);
        }
    }

    private void AdjustSpeed(float factor)
    {
        _speedMultiplier = Mathf.Clamp(
            _speedMultiplier * factor,
            MinSpeedMultiplier,
            MaxSpeedMultiplier);

        GD.Print($"Speed multiplier: {_speedMultiplier:0.00}x");
    }

    public override void _IntegrateForces(PhysicsDirectBodyState3D state)
    {
        // WASD (forward is -Z)
        Vector3 input = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) input.Z -= 1f;
        if (Input.IsKeyPressed(Key.S)) input.Z += 1f;
        if (Input.IsKeyPressed(Key.A)) input.X -= 1f;
        if (Input.IsKeyPressed(Key.D)) input.X += 1f;

        // Rotate input by yaw so "forward" follows where the camera is facing
        Vector3 dir = new Basis(Vector3.Up, _yaw) * input.Normalized();

        if (_freeCamMode)
        {
            // Q = up, E = down
            float vertical = 0f;
            if (Input.IsKeyPressed(Key.E)) vertical += 1f;
            if (Input.IsKeyPressed(Key.Q)) vertical -= 1f;

            float speed = FreeCamSpeed * _speedMultiplier;

            // No gravity, no collisions: set the full velocity directly
            state.LinearVelocity = new Vector3(
                dir.X * speed,
                vertical * speed,
                dir.Z * speed);
            return;
        }

        // Normal mode: set horizontal velocity only; leave Y alone so gravity and jumps still work
        float moveSpeed = MoveSpeed * _speedMultiplier;

        Vector3 vel = state.LinearVelocity;
        vel.X = dir.X * moveSpeed;
        vel.Z = dir.Z * moveSpeed;

        if (Input.IsKeyPressed(Key.Space) && IsGrounded(state))
            vel.Y = JumpVelocity;

        state.LinearVelocity = vel;
    }

    // Grounded if any contact normal points mostly upward (about 45 degrees max slope)
    private static bool IsGrounded(PhysicsDirectBodyState3D state)
    {
        for (int i = 0; i < state.GetContactCount(); i++)
        {
            if (state.GetContactLocalNormal(i).Y > 0.7f)
                return true;
        }
        return false;
    }
}