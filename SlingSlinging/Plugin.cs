using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;


// more stable positioning within your thorax 

namespace SlingSlinging
{
    [BepInPlugin("com.roachyong.slingslinging", "Sling Slinging", "0.3.5")]
    public class Plugin : BaseUnityPlugin
    {
        private ConfigEntry<bool> _enable, _hideAiming;
        private GameObject _Copy;
        private Item _copiedItem;
        private Vector3 _smoothed, _velocity;
        private bool _settled; // false = no current position
        private ConfigEntry<float> _maxDistance;
        private ConfigEntry<float> _smoothTime;
        private float _crouchAmount, _crouchSpeed;
        private int _signature;
        private float _nextCheck;

        // slider values
        private ConfigEntry<float> _right, _up, _forward;
        // Rotation Values
        private ConfigEntry<float> _rotX, _rotY, _rotZ;
        // crouch values
        private ConfigEntry<float> _crouchRight, _crouchUp, _crouchForward;
        private void Awake()
        {
            // toggleable options
            _enable = Config.Bind("General", "Enable", true, "Enable Sling Slinging");
            _hideAiming = Config.Bind("General", "Hide while aiming", false, "Hide the slung weapon while you aim down sights");
            
            // Standing Positions
            _right = Config.Bind("1. Weapon Position", "Right", 0.3f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _up = Config.Bind("1. Weapon Position", "Up", 0.05f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _forward = Config.Bind("1. Weapon Position", "Forward", -0.25f,  
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            
            // Crouching positions
            _crouchRight = Config.Bind("2. Crouch Position", "Right", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _crouchUp = Config.Bind("2. Crouch Position", "Up", 0.2f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _crouchForward = Config.Bind("2. Crouch Position", "Forward", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            
            // smoothdamping distance limit
            _smoothTime = Config.Bind("3. Weapon Smoothing", "Smooth Time",0.08f, 
                new ConfigDescription("",new AcceptableValueRange<float>(0.01f, 0.5f)));
            _maxDistance = Config.Bind("3. Weapon Smoothing", "Maximum Drift", 0.2f,
                new ConfigDescription("", new AcceptableValueRange<float>(0f, 0.3f)));
            
            // Rotation Axis Sliders
            _rotX = Config.Bind("4. Weapon Rotation", "X-Rotation", 35.0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _rotY = Config.Bind("4. Weapon Rotation", "Y-Rotation", -90.0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _rotZ = Config.Bind("4. Weapon Rotation", "Z-Rotation", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            Logger.LogInfo("Sling Slinging plugin is loaded!");
        }

        private void LateUpdate() 
        {
            Player player = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer : null;
            if (!_enable.Value || player == null || !player.HealthController.IsAlive || player.HandsController == null) // check if player is alive has hands and is not null before continuing
            {
                if (_Copy != null) Remove();
                return;
            }

            InventoryEquipment equipment = player.Inventory.Equipment;
            Item primary = equipment.GetSlot(EquipmentSlot.FirstPrimaryWeapon).ContainedItem;
            Item held = player.HandsController.Item;
            bool holdingSecondary = held != null &&
            (held == equipment.GetSlot(EquipmentSlot.Holster).ContainedItem || held == equipment.GetSlot(EquipmentSlot.SecondPrimaryWeapon).ContainedItem);
            
            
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

            if (_hideAiming.Value && player.ProceduralWeaponAnimation.IsAiming)
            {
                Hide();
                return;
            }

            if (player.MouseLookControl || Camera.main != null && Camera.main.transform.forward.y > 0.5f)
            {
                bool crouched = player.MovementContext.PoseLevel < 0.5f;

                if ((player.MouseLookControl && crouched) ||
                    (Camera.main != null && Camera.main.transform.forward.y > 0.5f))
                {
                    Hide();
                    return;
                }
            }

            if (_Copy != null && Time.time >= _nextCheck)
{
    _nextCheck = Time.time + 0.5f;
    if (player.PlayerBody.SlotViews.TryGetByKey(EquipmentSlot.FirstPrimaryWeapon, out var view)
        && view.Model != null && ModelSignature(view.Model) != _signature)
        Remove();
}

            if (_Copy == null || _copiedItem != primary)
            {
                Remove();
                Create(player, primary);
            }
            if (_Copy == null) return;
            _Copy.SetActive(true);

            Quaternion facing = Quaternion.Euler(0f, player.Rotation.x, 0f);
            Vector3 offset = new Vector3(_right.Value, _up.Value, _forward.Value);

            float crouch = 1f - player.MovementContext.PoseLevel;   // 0 standing, 1 crouched
            if (!_settled) _crouchAmount = crouch; // start with no sliding
            _crouchAmount = Mathf.SmoothDamp(_crouchAmount, crouch, ref _crouchSpeed, 0.2f);
            
            offset += new Vector3(
                _crouchRight.Value, 
                _crouchUp.Value, 
                _crouchForward.Value) 
                * _crouchAmount; // crouch values * crouch level
            Vector3 velocity = player.Velocity; // player velocity
            float speed = new Vector2(velocity.x, velocity.z).magnitude; // movement speed calculation
            float sway = Mathf.Sin(Time.time * 5f) * Mathf.Min(speed, 3f);
            float swayStrength = 0.01f;

            Vector3 feet = player.Transform.Original.position;
            // where the gun wnats to be, from your body's point of view
            Vector3 target = Quaternion.Inverse(facing) * (player.PlayerBones.Ribcage.Original.position - feet) + offset;
            
            if (!_settled)
            {
                _smoothed = target;
                _velocity = Vector3.zero;
                _settled = true;
            }

            // Follow the chest
            _smoothed = Vector3.SmoothDamp(_smoothed, target, ref _velocity, _smoothTime.Value);
            // Drift Distance
            Vector3 difference = _smoothed - target;
            if (difference.magnitude > _maxDistance.Value)
            {
                _smoothed = target + Vector3.ClampMagnitude(difference, _maxDistance.Value);
                _velocity = Vector3.zero;
            }
            float bounce = sway * swayStrength;

            _Copy.transform.position = feet + facing * _smoothed + Vector3.up * bounce;
            _Copy.transform.rotation = facing * Quaternion.Euler(0f, 0f, bounce * 100f) * Quaternion.Euler(_rotX.Value, _rotY.Value, _rotZ.Value);
        }

        private void Create(Player player, Item primary)
        {
            if (!player.PlayerBody.SlotViews.TryGetByKey(EquipmentSlot.FirstPrimaryWeapon, out var view) || view.Model == null)
                return;

            _Copy = new GameObject("SlingedCopy");

            MeshRenderer[] parts = view.Model.GetComponentsInChildren<MeshRenderer>();

            int count = 0;
            foreach (MeshRenderer part in parts)
            {
                if (part.name.EndsWith("LOD1") || part.name.Contains("MuzzleJetCombinedMesh"))
                    continue;

                MeshFilter source = part.GetComponent<MeshFilter>();
                if (source == null) continue;

                GameObject piece = new GameObject(part.name);
                piece.transform.SetParent(_Copy.transform, false);

                Transform model = view.Model.transform;
                piece.transform.localPosition = model.InverseTransformPoint(part.transform.position);
                piece.transform.localRotation = Quaternion.Inverse(model.rotation) * part.transform.rotation;
                piece.transform.localScale = part.transform.lossyScale;
                piece.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                piece.AddComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
                count++;
            }

            if (count == 0)
            {
                if (Time.frameCount % 60 == 0) Logger.LogInfo($"Nothing to copy yet, renderers found: {parts.Length}");
                Remove();
                return;
            }

            _copiedItem = primary;
            _signature = ModelSignature(view.Model);
            Logger.LogInfo($"{view.Model.name}: {count} pieces");
        }

        private void Hide()
        {
            if (_Copy != null) _Copy.SetActive(false);
            _settled = false;
        }

        private int ModelSignature(GameObject model)
        {
            int hash = 17;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null) hash = hash * 31 + filter.sharedMesh.GetInstanceID();
            return hash;
        }

        private void Remove()
        {
            if (_Copy != null) Destroy(_Copy);
            _Copy = null;
            _copiedItem = null;
            _settled = false;
        }
    }
}