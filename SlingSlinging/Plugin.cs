using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;


// Bounce sway when sprinting and turning sharply
// Smoothly follow the player's chest position
// Audio Effects: Add a subtle sound effect when the weapon swings or hits the player's body, enhancing immersion.


namespace SlingSlinging
{
    [BepInPlugin("com.roachyong.slingslinging", "Sling Slinging", "0.7.2")]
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
        // Weapon Strap
        private GameObject _gunStrap;
        private LineRenderer _strap;
        private Transform _rearAttachment, _frontAttachment, _handguardAttachment;
        private ConfigEntry<float> _slingSag;
        // Weapon Swing
        private float _lastYaw, _turnSwing, _turnVelocity;
        // Weapon Sway
        ConfigEntry<float> _swayStrength;

        // slider values
        private ConfigEntry<float> _right, _up, _forward;
        // Rotation Values
        private ConfigEntry<float> _rotX, _rotY, _rotZ;
        // crouch values
        private ConfigEntry<float> _crouchRight, _crouchUp, _crouchForward;
        // Shoulder Values
        private ConfigEntry<float> _shoulderRight, _shoulderUp, _shoulderForward;
        // Sling Values
        private ConfigEntry<float> _stockRight, _stockUp, _stockForward;
        // Front Values
        private ConfigEntry<float> _barrelRight, _barrelUp, _barrelForward;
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

            // Sway Strength
            _swayStrength = Config.Bind("3. Weapon Smoothing", "Sway Strength", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(0f, 0.1f)));

            // Sling Positioning
            _stockRight = Config.Bind("4. Sling Position", "Sling Right", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f), 
                new ConfigurationManagerAttributes { IsAdvanced = true }));
            _stockUp = Config.Bind("4. Sling Position", "Sling Up", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _stockForward = Config.Bind("4. Sling Position", "Sling Forward", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            
            // Shoulder Positioning
            _shoulderRight = Config.Bind("4. Sling Position", "Shoulder Right", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _shoulderUp = Config.Bind("4. Sling Position", "Shoulder Up", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _shoulderForward = Config.Bind("4. Sling Position", "Shoulder Forward", 0f,
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));

            // Front Positioning
            _barrelRight = Config.Bind("4. Sling Position", "Front Right", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _barrelUp = Config.Bind("4. Sling Position", "Front Up", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _barrelForward = Config.Bind("4. Sling Position", "Front Forward", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            // Sling sagging
            _slingSag = Config.Bind("4. Sling Position", "Sling Sag", 0.02f,
                new ConfigDescription("", new AcceptableValueRange<float>(0f, 0.1f),
                    new ConfigurationManagerAttributes { IsAdvanced = true }));

            // Rotation Axis Sliders
            _rotX = Config.Bind("5. Weapon Rotation", "X-Rotation", 35.0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _rotY = Config.Bind("5. Weapon Rotation", "Y-Rotation", -90.0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            _rotZ = Config.Bind("5. Weapon Rotation", "Z-Rotation", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f), 
                    new ConfigurationManagerAttributes { IsAdvanced = true }));
            
            
            // Log that the plugin is loaded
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

            bool crouched = player.MovementContext.PoseLevel < 0.5f;
            if (player.MouseLookControl || Camera.main != null && Camera.main.transform.forward.y > 0.5f)
            {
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
            
            // Standing Offset
            Vector3 offset = new Vector3(
                _right.Value, 
                _up.Value, 
                _forward.Value);

            float crouch = 1f - player.MovementContext.PoseLevel;   // 0 standing, 1 crouched
            if (!_settled) _crouchAmount = crouch; // start with no sliding
            _crouchAmount = Mathf.SmoothDamp(_crouchAmount, crouch, ref _crouchSpeed, 0.2f);
            
            // Crouch Offset
            offset += new Vector3(
                _crouchRight.Value, 
                _crouchUp.Value, 
                _crouchForward.Value) 
                * _crouchAmount; // crouch values * crouch level
            
            Vector3 velocity = player.Velocity; // player velocity
            float speed = new Vector2(velocity.x, velocity.z).magnitude; // movement speed calculation
            float sway = Mathf.Sin(Time.time * 5f) * Mathf.Min(speed, 3f);

            Vector3 feet = player.Transform.Original.position;
            // where the gun wnats to be, from your body's point of view
            Vector3 target = Quaternion.Inverse(facing) * (player.PlayerBones.Ribcage.Original.position - feet) + offset;
            
            if (!_settled)
            {
                _smoothed = target;
                _velocity = Vector3.zero;
                _settled = true;
                _lastYaw = player.Rotation.x;
                _turnSwing = _turnVelocity = 0f;
            }

            float yaw = player.Rotation.x;
            float turnRate = 0f;
            if (Time.deltaTime > 0f)
                turnRate = Mathf.DeltaAngle(_lastYaw, yaw) / Time.deltaTime;
            _lastYaw = yaw;

            float wanted = Mathf.Clamp(-turnRate * 0.05f, -8f, 8f);
            float dt = Mathf.Min(Time.deltaTime, 0.03f);

            _turnVelocity += (wanted - _turnSwing) * 120f * dt; // pulling
            _turnVelocity *= Mathf.Exp(-9f * dt); // damping
            _turnSwing += _turnVelocity * dt;

            // Follow the chest
            _smoothed = Vector3.SmoothDamp(_smoothed, target, ref _velocity, _smoothTime.Value);
            // Drift Distance
            Vector3 difference = _smoothed - target;
            if (difference.magnitude > _maxDistance.Value)
            {
                _smoothed = target + Vector3.ClampMagnitude(difference, _maxDistance.Value);
                _velocity = Vector3.zero;
            }
            float bounce = sway * _swayStrength.Value;

            _Copy.transform.position = feet + facing * _smoothed + Vector3.up * bounce + facing * Vector3.right * (_turnSwing * 0.005f);
            _Copy.transform.rotation = facing * Quaternion.Euler(0f, _turnSwing, bounce * 100f) * Quaternion.Euler(_rotX.Value, _rotY.Value, _rotZ.Value);

            // Sling Positioning
            Vector3 shoulder = player.PlayerBones.Ribcage.Original.position + facing * new Vector3(_shoulderRight.Value, _shoulderUp.Value, _shoulderForward.Value); //Right, up, forward
            Vector3 stockNudge = _Copy.transform.TransformDirection(
                new Vector3(_stockRight.Value, _stockUp.Value, _stockForward.Value));
            Vector3 barrelNudge = _Copy.transform.TransformDirection(
                new Vector3(_barrelRight.Value, _barrelUp.Value, _barrelForward.Value));

            Vector3 rear = _rearAttachment != null ? _rearAttachment.position : _Copy.transform.position;
            Vector3 front;
            if (_frontAttachment != null)
                front = _frontAttachment.position;
            else if (_handguardAttachment != null)
                front = _handguardAttachment.position;
            else
                front = _Copy.transform.position;


            Vector3 stockAttachment = rear + stockNudge;
            Vector3 barrelAttachment = front + barrelNudge;
            DrawStrapHalf(stockAttachment, shoulder, 0);
            DrawStrapHalf(shoulder, barrelAttachment, 5);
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
                
                if (part.name.StartsWith("stock")) _rearAttachment = AddMarker(piece, source.sharedMesh);

                if (part.name.StartsWith("gas")) _frontAttachment = AddMarker(piece, source.sharedMesh);

                if (part.name.StartsWith("handguard")) _handguardAttachment = AddMarker(piece, source.sharedMesh);
                count++;
            }

            if (count == 0)
            {
                if (Time.frameCount % 60 == 0) Logger.LogInfo($"Nothing to copy yet, renderers found: {parts.Length}");
                Remove();
                return;
            }
            
            CreateStrap();
            
            _copiedItem = primary;
            _signature = ModelSignature(view.Model);
            Logger.LogInfo($"{view.Model.name}: {count} pieces");
        }

        private Transform AddMarker(GameObject piece, Mesh mesh)
        {
            Transform marker = new GameObject("StrapPoint").transform;
            marker.SetParent(piece.transform, false);
            marker.localPosition = mesh.bounds.center; // Middle
            return marker;
        }

        private void CreateStrap()
        {
            _gunStrap = new GameObject("GunStrap");
            _gunStrap.transform.SetParent(_Copy.transform, false);
            _strap = _gunStrap.AddComponent<LineRenderer>();
            _strap.positionCount = 11;
            _strap.startWidth = 0.01f;
            _strap.endWidth = 0.01f;
            _strap.useWorldSpace = true;

            var firstMaterial = _Copy.transform.GetChild(0).GetComponent<MeshRenderer>().sharedMaterial;
            _strap.material = firstMaterial;
        }

        private void DrawStrapHalf(Vector3 from, Vector3 to, int firstIndex)
        {
            for (int i = 0; i <= 5; i++)
            {
                float t = i / 5f;
                Vector3 point = Vector3.Lerp(from, to, t);
                point += Vector3.down * Mathf.Sin(t * Mathf.PI) * _slingSag.Value; // Add a curve to the strap
                _strap.SetPosition(firstIndex + i, point);
            }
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
            _frontAttachment = null;
            _rearAttachment = null;
            _handguardAttachment = null;
        }
    }
}