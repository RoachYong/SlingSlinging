using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;


// create f12 menu settings
// start by creating a class that inherits from BaseUnityPlugin
// load weapon to be displayed infront of player when unequipped

namespace SlingSlinging
{
    [BepInPlugin("com.roachyong.slingslinging", "Sling Slinging", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        private ConfigEntry<bool> _enable, _hideAiming;
        private GameObject _Copy;
        private Item _copiedItem;

        // slider values
        private ConfigEntry<float> _right, _up, _forward;
        // Rotation Values
        private ConfigEntry<float> _rotX, _rotY, _rotZ;
        private void Awake()
        {
            _enable = Config.Bind("General", "Enable", true, "Enable Sling Slinging");
            _hideAiming = Config.Bind("General", "Hide while aiming", false, "Hide the slung weapon while you aim down sights");
            _right = Config.Bind("1. Weapon Position", "Right", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _up = Config.Bind("1. Weapon Position", "Up", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _forward = Config.Bind("1. Weapon Position", "Forward", 0f,  
                new ConfigDescription("", new AcceptableValueRange<float>(-1f, 1f)));
            _rotX = Config.Bind("2. Weapon Rotation", "X-Rotation", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f)));
            _rotY = Config.Bind("2. Weapon Rotation", "Y-Rotation", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f)));
            _rotZ = Config.Bind("2. Weapon Rotation", "Z-Rotation", 0f, 
                new ConfigDescription("", new AcceptableValueRange<float>(-180f, 180f)));
            Logger.LogInfo("Sling Slinging plugin is loaded!");
        }

        // get the main player item
        // if it has same name as last frame, stop
        // log and remember item name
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
                Remove();
                return;
            }

            if (_hideAiming.Value && player.ProceduralWeaponAnimation.IsAiming)
            {
                Remove();
                return;
            }

            if (_Copy == null || _copiedItem != primary )
            {
                Remove();
                Create(player, primary);
            }
            
            Quaternion facing = Quaternion.Euler(0f, player.Rotation.x, 0f);
            Vector3 offset = new Vector3(_right.Value, _up.Value, _forward.Value);
            _Copy.transform.position = player.PlayerBones.Ribcage.Original.position + facing * offset;
            _Copy.transform.rotation = facing * Quaternion.Euler(_rotX.Value, _rotY.Value, _rotZ.Value);
        }

        private void Create(Player player, Item primary)
        {
            _Copy = new GameObject("SlingedCopy");

            _copiedItem = primary;
            Logger.LogInfo("Item has been created");

            if (player.PlayerBody.SlotViews.TryGetByKey(EquipmentSlot.FirstPrimaryWeapon, out var view) && view.Model != null) 
            {
                Logger.LogInfo(view.Model.name);

                MeshRenderer[] parts = view.Model.GetComponentsInChildren<MeshRenderer>();

                foreach (MeshRenderer part in parts)
                {
                    
                    if (part.name.EndsWith("LOD1") || part.name.Contains("MuzzleJetCombinedMesh"))
                    {
                        continue;   // jump to the next part
                    }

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
                }
            }
        }
        private void Remove()
        {
            if (_Copy != null) Destroy(_Copy);
            _Copy = null;
            _copiedItem = null;
        }
    }
}
