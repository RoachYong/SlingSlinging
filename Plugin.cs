/* Roach Yong 
 * 2026-12-23
 * Version 0.7.0
 */

using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using System.Collections.Generic;
using UnityEngine;

namespace SlingTest;

[BepInPlugin("com.example.slingtest", "Sling Test", "0.7.0")]
public class Plugin : BaseUnityPlugin
{
    private ConfigEntry<bool> _enabled, _hideAiming;
    private ConfigEntry<float> _rotX, _rotY, _rotZ;
    private ConfigEntry<bool> _hideFreeLook;
    private GameObject _copy;
    private Item _copiedItem;
    private ConfigEntry<float> _torsoRight, _torsoUp, _torsoForward;
    // Smoothing: where the gun sits relative to your feet, from your body's point of view
    private ConfigEntry<float> _smoothing;
    private Vector3 _offset, _offsetSpeed;
    private bool _settled; // false = jump straight to the target on the next frame
    private float _speed, _lift;
    private readonly List<MeshFilter> _filters = new List<MeshFilter>(64); // reused, so checks don't create garbage
    // Bones are used for collision detection, so the copy doesn't clip through the player's legs
    private ConfigEntry<bool> _showBones;
    private Player _bonesOwner;
    private Transform[] _bones;
    private static readonly string[] _BoneNames =
    {
        "Base HumanRibcage",
        "Base HumanPelvis",
        "Base HumanLThigh1",
        "Base HumanLCalf",
        "Base HumanLFoot",
        "Base HumanRThigh1",
        "Base HumanRCalf",
        "Base HumanRFoot"
    };
    private ConfigEntry<float> _thighRadius;
    private Vector3 _gunStart, _gunEnd;
    private float _push, _pushSpeed;
    private readonly Vector3[] _points = new Vector3[13]; // points along the gun, shared by both checks
    private ConfigEntry<float> _crouchRight, _crouchUp, _crouchForward;
    // Sway and bob based on movement speed
    private ConfigEntry<float> _swayStrength;
    private Vector3 _lastFeet;
    private float _swayAmount, _swayPhase;
    private float _heightSpeed;
    // Prone Invisibility
    private ConfigEntry<bool> _hideProne;
    private ConfigEntry<float> _proneRight, _proneUp, _proneForward;
    private float _proneBlend;
    // attachment updates
    private int _modelSignature;
    private float _nextCheck;
    // Tracks chest from pov
    private ConfigEntry<float> _runForward;
    // weapon compatibility
    private ConfigEntry<Vector3> _weaponOffset, _weaponRotation;

    private void Awake() // BepInEx calls this when the plugin is loaded, before the game starts
    {
        _showBones = Config.Bind("4. Debug", "Show bones", false, Advanced("Mark the bones used for collision"));
        _enabled = Config.Bind("1. General", "Enabled", true, "Show the primary weapon while a secondary is in your hands");
        _hideAiming = Config.Bind("1. General", "Hide while aiming", true, "Hide the slung weapon while you aim down sights");
        _hideFreeLook = Config.Bind("1. General", "Hide while free looking", false, "Hide the slung weapon while you are free looking");
        _hideProne = Config.Bind("1. General", "Hide while prone", true, "Hide the slung weapon while lying down");
        _rotX = Slider("Rotation X", 45f, -180f, 180f);
        _rotY = Slider("Rotation Y", -90f, -180f, 180f);
        _rotZ = Slider("Rotation Z", -14.4f, -180f, 180f);
        var range = new AcceptableValueRange<float>(-0.8f, 0.8f);
        _torsoRight = Config.Bind("3. Torso position", "Right", 0.18f, new ConfigDescription("", range));
        _torsoUp = Config.Bind("3. Torso position", "Up", 0.24f, new ConfigDescription("", range));
        _torsoForward = Config.Bind("3. Torso position", "Forward", 0.18f, new ConfigDescription("", range));
        _thighRadius = Config.Bind("5. Collision", "Thigh thickness", 0.12f,
        new ConfigDescription("", new AcceptableValueRange<float>(0f, 0.4f)));
        _crouchRight = Config.Bind("6. Crouch adjustment", "Right", 0.05f, new ConfigDescription("", range));
        _crouchUp = Config.Bind("6. Crouch adjustment", "Up", 0.2f, new ConfigDescription("", range));
        _crouchForward = Config.Bind("6. Crouch adjustment", "Forward", 0.03f, new ConfigDescription("", range));
        _swayStrength = Config.Bind("7. Sway", "Strength", 1f,
        new ConfigDescription("", new AcceptableValueRange<float>(0f, 3f)));
        _proneRight = Config.Bind("8. Prone", "Right", -0.2f, Advanced("", range));
        _proneUp = Config.Bind("8. Prone", "Up", 0f, Advanced("", range));
        _proneForward = Config.Bind("8. Prone", "Forward", 0f, Advanced("", range));
        _runForward = Config.Bind("9. Movement", "Move forward when running", 0.25f,
        new ConfigDescription("", new AcceptableValueRange<float>(0f, 0.6f)));
        // Weapon types are used to save different settings for different guns, so you can have a different position for an assault rifle than a sniper rifle
        string[] types = { "assaultRifle", "assaultCarbine", "marksmanRifle", "sniperRifle",
                   "smg", "shotgun", "machinegun", "grenadeLauncher" };
        foreach (string type in types)
        {
            BindWeaponType(type);
        }
        _smoothing = Config.Bind("9. Movement", "Smoothing", 0.06f,
            new ConfigDescription("Higher is smoother, but the gun trails more", new AcceptableValueRange<float>(0.01f, 0.25f)));
        Presets.Setup(Config, Logger);
        Logger.LogInfo("Sling Test loaded");
    }

    private ConfigEntry<float> Slider(string name, float value, float min, float max)
    {
        return Config.Bind("2. Position (from view)", name, value,
            new ConfigDescription("", new AcceptableValueRange<float>(min, max)));
    }

    // LateUpdate runs after the character animation, so the copy doesn't lag behind the body
    private void LateUpdate()
    {
        Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
        if (!_enabled.Value || player == null || !player.HealthController.IsAlive || player.HandsController == null)
        {
            Remove();
            return;
        }

        InventoryEquipment equipment = player.Inventory.Equipment;
        Item primary = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon).ContainedItem;
        Item held = player.HandsController.Item;
        bool holdingSecondary = held != null &&
            (held == equipment.GetSlot(EquipmentSlot.Holster).ContainedItem ||
             held == equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon).ContainedItem);

        if (primary == null)
        {
            Remove();
            return;
        }

        if (!holdingSecondary)
        {
            Hide();
            return;
        }

        if (_copy != null && Time.time >= _nextCheck)
        {
            _nextCheck = Time.time + 0.5f;
            if (player.PlayerBody.SlotViews.TryGetByKey(EquipmentSlot.FirstPrimaryWeapon, out var view) &&
                view.Model != null && ModelSignature(view.Model.transform) != _modelSignature)
            {
                Remove();
            }
        }

        if (_copy == null || _copiedItem != primary)
        {
            Remove();
            Create(player, primary);
        }

        if (_copy == null)
        {
            return;
        }

        // Decide once, so the copy isn't switched on and off again in the same frame
        bool prone = player.IsInPronePose;
        bool hidden = player.PointOfView != EPointOfView.FirstPerson
            || (prone && _hideProne.Value)
            || (_hideAiming.Value && player.ProceduralWeaponAnimation != null && player.ProceduralWeaponAnimation.IsAiming)
            || (_hideFreeLook.Value && (player.MouseLookControl || player.HeadRotation.sqrMagnitude > 1f));
        if (hidden)
        {
            Hide();
            return;
        }
        _copy.SetActive(true);

        Place(player, prone);
    }

    private void Place(Player player, bool prone)
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // paused

        if (player != _bonesOwner) Findbones(player);

        Quaternion facing = Quaternion.Euler(0f, player.Rotation.x, 0f);
        Quaternion toBody = Quaternion.Inverse(facing);
        Vector3 feet = player.Transform.Original.position;

        if (!_settled) _lastFeet = feet; // no false burst of speed after being hidden
        UpdateSpeed(feet, dt);

        _proneBlend = Mathf.MoveTowards(_proneBlend, prone ? 1f : 0f, dt * 2f);
        float crouch = (1f - Mathf.Clamp01(player.MovementContext.PoseLevel)) * (1f - _proneBlend);

        // 1. Add up where the gun wants to be (right, up, forward)
        Vector3 target = toBody * (player.PlayerBones.Ribcage.Original.position - feet);
        target += new Vector3(_torsoRight.Value, _torsoUp.Value, _torsoForward.Value);
        target += new Vector3(_crouchRight.Value, _crouchUp.Value, _crouchForward.Value) * crouch;
        target += new Vector3(_proneRight.Value, _proneUp.Value, _proneForward.Value) * _proneBlend;
        target += Vector3.forward * (_runForward.Value * _swayAmount);
        target += _weaponOffset.Value;

        // 2. Smooth it in one place. Height follows a bit faster, so standing up doesn't lag
        if (!_settled)
        {
            _offset = target;
            _offsetSpeed = Vector3.zero;
            _heightSpeed = _push = _pushSpeed = _lift = 0f;
            _settled = true;
        }
        float height = Mathf.SmoothDamp(_offset.y, target.y, ref _heightSpeed, _smoothing.Value * 0.8f);
        _offset = Vector3.SmoothDamp(_offset, target, ref _offsetSpeed, _smoothing.Value);
        _offset.y = height;

        // 3. Sway goes on after smoothing, so it isn't dampened
        float strength = _swayAmount * _swayStrength.Value;
        float swayX = Mathf.Sin(_swayPhase) * strength;
        float swayY = Mathf.Cos(_swayPhase * 2f) * strength;

        Vector3 position = feet + facing * (_offset + new Vector3(swayX * 0.015f, swayY * 0.008f, 0f));
        Quaternion rotation = facing * Quaternion.Euler(swayY * 3f, 0f, swayX * 5f)
            * Quaternion.Euler(_rotX.Value, _rotY.Value, _rotZ.Value)
            * Quaternion.Euler(_weaponRotation.Value);

        // 4. Keep it out of the leg and away from your eyes
        for (int i = 0; i < _points.Length; i++)
        {
            _points[i] = position + rotation * Vector3.Lerp(_gunStart, _gunEnd, i / (_points.Length - 1f));
        }
        Vector3 push = PushFromThigh(facing, dt);
        position += push;
        position += Vector3.down * CameraLift(push, dt);

        _copy.transform.SetPositionAndRotation(position, rotation);
    }

    // Player movement arrives in uneven steps, so smooth the speed before using it
    private void UpdateSpeed(Vector3 feet, float dt)
    {
        Vector3 moved = feet - _lastFeet;
        _lastFeet = feet;
        moved.y = 0f;

        float raw = moved.magnitude / dt;
        if (raw > 10f) raw = _speed; // a teleport, not real movement

        _speed = Mathf.Lerp(_speed, raw, 1f - Mathf.Exp(-8f * dt)); // same feel at any frame rate
        _swayAmount = Mathf.Clamp01(_speed / 5f);
        _swayPhase = (_swayPhase + _speed * 2.2f * dt) % (2f * Mathf.PI);
    }

    // Moves the gun down if it gets too close to the camera: quickly in, slowly back
    private float CameraLift(Vector3 push, float dt)
    {
        float needed = 0f;
        Camera cam = Camera.main;
        if (cam != null)
        {
            const float minDistance = 0.35f;
            Vector3 eye = cam.transform.position - push;
            float closest = float.MaxValue;
            foreach (Vector3 point in _points)
            {
                closest = Mathf.Min(closest, (point - eye).sqrMagnitude);
            }
            needed = Mathf.Max(0f, minDistance - Mathf.Sqrt(closest));
        }
        float rate = needed > _lift ? 20f : 6f;
        _lift = Mathf.Lerp(_lift, needed, 1f - Mathf.Exp(-rate * dt));
        return _lift;
    }

    private void Hide()
    {
        if (_copy != null && _copy.activeSelf)
        {
            _copy.SetActive(false);
        }
        _settled = false;
        _speed = _swayAmount = 0f;
    }

    // Copies only the meshes, so none of the game's weapon scripts run on the copy
    private void Create(Player player, Item primary)
    {
        if (!player.PlayerBody.SlotViews.TryGetByKey(EquipmentSlot.FirstPrimaryWeapon, out var view) || view.Model == null)
        {
            return; // if the player doesn't have a view for the primary weapon, don't create a copy
        }

        Transform source = view.Model.transform;
        _modelSignature = ModelSignature(source);
        var lowerDetail = new HashSet<Renderer>();
        foreach (LODGroup group in source.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();
            for (int i = 1; i < lods.Length; i++)
            {
                lowerDetail.UnionWith(lods[i].renderers);
            }
            if (lods.Length > 0)
            {
                lowerDetail.ExceptWith(lods[0].renderers);
            }
        }

        _copy = new GameObject("SlingTestCopy");
        int parts = 0;
        foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(false))
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            if (lowerDetail.Contains(renderer) || filter == null || filter.sharedMesh == null ||
                renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
            {
                continue;
            }

            var part = new GameObject(renderer.name);
            part.transform.SetParent(_copy.transform, false);
            part.transform.localPosition = source.InverseTransformPoint(renderer.transform.position);
            part.transform.localRotation = Quaternion.Inverse(source.rotation) * renderer.transform.rotation;
            part.transform.localScale = renderer.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            parts++;
        }

        if (parts == 0) // Destroy copy if no meshes were copied, so it doesn't stay in the scene forever
        {
            Destroy(_copy);
            _copy = null;
            return;
        }
        MeasureGun();
        _copiedItem = primary;
        LoadWeaponSettings(primary);
        Logger.LogInfo($"Slung weapon copy created with {parts} parts");
    }
    private void Findbones(Player player)
    {
        Transform[] all = player.GetComponentsInChildren<Transform>(true);
        _bones = new Transform[_BoneNames.Length];
        for (int i = 0; i < _BoneNames.Length; i++)
        {

            foreach (Transform t in all)
            {
                if (t.name == _BoneNames[i])
                {
                    _bones[i] = t;
                    break;
                }
            }
            Logger.LogInfo($"Bone {_BoneNames[i]} {(_bones[i] != null ? "found" : "not found")}");
        }
        _bonesOwner = player;
    }
    private void OnGUI()
    {
        // OnGUI runs several times a frame; only drawing matters here
        if (!_showBones.Value || Event.current.type != EventType.Repaint)
        {
            return;
        }

        Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
        Camera cam = Camera.main;
        if (player == null || cam == null) return;
        if (player != _bonesOwner) Findbones(player);

        float scale = (float)Screen.width / cam.pixelWidth; // DLSS / FSR scaling
        foreach (Transform bone in _bones)
        {
            if (bone == null) continue;
            Vector3 p = cam.WorldToScreenPoint(bone.position);
            if (p.z > 0f)
            {
                GUI.Label(new Rect(p.x * scale - 5f, Screen.height - p.y * scale - 10f, 200f, 20f), "● " + bone.name);
            }

        }
    }

    // Works out a line running along the gun's longest side
    private void MeasureGun()
    {
        var bounds = new Bounds();
        bool first = true;
        foreach (MeshFilter filter in _copy.GetComponentsInChildren<MeshFilter>())
        {
            Vector3 min = filter.sharedMesh.bounds.min, max = filter.sharedMesh.bounds.max;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                Vector3 point = _copy.transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (first)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }
        }
        Vector3 size = bounds.size;
        int axis = size.x > size.y && size.x > size.z ? 0 : (size.y > size.z ? 1 : 2);
        _gunStart = _gunEnd = bounds.center;
        _gunStart[axis] = bounds.min[axis];
        _gunEnd[axis] = bounds.max[axis];

    }

    // Pushes outward (left) only, so the direction can't flip as your leg swings
    private Vector3 PushFromThigh(Quaternion facing, float dt)
    {
        if (_bones == null || _bones[2] == null || _bones[3] == null) return Vector3.zero;

        Vector3 hip = _bones[2].position;          // LThigh1
        Vector3 thigh = _bones[3].position - hip;  // down to the knee (LCalf)
        Vector3 outward = facing * Vector3.left;
        float radiusSquared = _thighRadius.Value * _thighRadius.Value;
        float inverseLength = 1f / Mathf.Max(thigh.sqrMagnitude, 0.0001f);
        float target = 0f;

        foreach (Vector3 point in _points)
        {
            float along = Mathf.Clamp01(Vector3.Dot(point - hip, thigh) * inverseLength);
            Vector3 away = point - (hip + thigh * along);
            float side = Vector3.Dot(away, outward);
            float rest = away.sqrMagnitude - side * side;
            if (rest < radiusSquared)
            {
                target = Mathf.Max(target, Mathf.Sqrt(radiusSquared - rest) - side);
            }
        }

        _push = Mathf.SmoothDamp(_push, Mathf.Min(target, 0.35f), ref _pushSpeed, 0.15f);
        return outward * _push;
    }

    private int ModelSignature(Transform source)
    {
        int hash = 17;
        source.GetComponentsInChildren(false, _filters);
        foreach (MeshFilter filter in _filters)
        {
            if (filter.sharedMesh == null)
            {
                continue;
            }
            Vector3 offset = source.InverseTransformPoint(filter.transform.position);
            hash = hash * 31 + filter.sharedMesh.GetInstanceID();
            hash = hash * 31 + Vector3Int.RoundToInt(offset * 100f).GetHashCode(); // nearest cm
        }
        return hash;
    }
    private void LoadWeaponSettings(Item weapon)
    {
        BindWeaponType(weapon is Weapon gun ? gun.WeapClass : "other");
    }

    // Creates the settings for a type, or returns the saved ones if they exist
    private void BindWeaponType(string type)
    {
        _weaponOffset = Config.Bind("10. Weapon position", type, Vector3.zero,
            Advanced("X = right, Y = up, Z = forward, in metres"));
        _weaponRotation = Config.Bind("11. Weapon rotation", type, Vector3.zero,
            Advanced("Extra rotation in degrees"));
    }

    private static ConfigDescription Advanced(string text = "", AcceptableValueBase values = null)
    {
        return new ConfigDescription(text, values, new ConfigurationManagerAttributes { IsAdvanced = true });
    }
    private void Remove()
    {
        if (_copy != null)
        {
            Destroy(_copy);
            Logger.LogInfo("Slung weapon copy removed");
        }
        _copy = null;
        _copiedItem = null;
        _settled = false;
    }
}
internal sealed class ConfigurationManagerAttributes
{
    public bool? IsAdvanced;
    public bool? HideDefaultButton;
    public System.Action<ConfigEntryBase> CustomDrawer;
}