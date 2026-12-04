using System;
using System.Collections.Generic;
using System.Linq;
using UdonSharp.CE.NetPhysics;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.SDKBase.Network;

namespace UdonSharp.CE.Editor.DevTools.Validation.Validators
{
    public sealed class NetPhysicsValidator : IValidator
    {
        public string Name => "NetPhysics setup";
        public string Category => "Networking";
        public string Description => "Checks physics worlds, entity identities and vehicle input.";
        public bool IsEnabledByDefault => true;

        public IEnumerable<ValidationIssue> Validate(ValidationContext context)
        {
            var entities = context.Behaviours.OfType<NetPhysicsEntity>().ToArray();
            var networkIds = FindNetworkIds(entities);
            foreach (var group in entities.GroupBy(FindWorld))
            {
                var ids = new HashSet<int>();
                foreach (NetPhysicsEntity entity in group)
                {
                    if (group.Key == null)
                        yield return Issue(entity, "Physics entity has no world",
                            "Parent it under a NetPhysicsWorld or assign World explicitly.");
                    if (entity.HasExplicitEntityId &&
                        (entity.EntityId > NetPhysicsEntity.MaxEntityId || !ids.Add(entity.EntityId)))
                        yield return Issue(entity, "Invalid or duplicate physics entity ID",
                            "Choose an unused ID from 0 to 65534 in this world.");
                    if (group.Key != null && !entity.HasExplicitEntityId &&
                        !entity.transform.IsChildOf(group.Key.transform))
                        yield return Issue(entity, "Entity outside its world's hierarchy needs a stable ID",
                            "Use Assign Stable Entity IDs on the world. The world discovers child entities at startup.",
                            () => AssignStableIds(group.Key) != 0);

                    if (entity.GetComponent<Rigidbody>() == null &&
                        new SerializedObject(entity).FindProperty("_rb").objectReferenceValue == null)
                        yield return Issue(entity, "Physics entity needs a Rigidbody",
                            "Add a Rigidbody to the entity or assign its body explicitly.");
                    if (entity.GetComponent<VRCObjectSync>() != null)
                        yield return Issue(entity, "VRCObjectSync conflicts with NetPhysics",
                            "Two systems will move the same Rigidbody. Remove VRCObjectSync from this physics entity.");
                    if (networkIds.TryGetValue(entity.gameObject, out var identity))
                    {
                        var currentTypes = NetworkIDAssignment.GetSerializedTypes(entity.gameObject);
                        if (identity.Pair.SerializedTypeNames == null ||
                            !identity.Pair.SerializedTypeNames.SequenceEqual(currentTypes))
                            yield return Issue(entity, "VRChat network ID has an outdated component list",
                                "Refresh the component list on this scene ID after editing its Udon components.",
                                () => UpdateNetworkId(identity.Container, identity.Pair));
                    }

                    if (entity is NetVehicle vehicle)
                    {
                        InputRecorder recorder = vehicle.Recorder;
                        if (recorder == null)
                            recorder = vehicle.GetComponent<InputRecorder>();
                        if (recorder == null)
                            yield return Issue(vehicle, "Vehicle needs an InputRecorder",
                                "Add an InputRecorder on the vehicle GameObject so it shares the driver's ownership.",
                                () => AddRecorder(vehicle));
                        else if (recorder.gameObject != vehicle.gameObject ||
                                 (recorder.World != null && recorder.World != group.Key))
                            yield return Issue(recorder, "Recorder must share the vehicle's world and owner",
                                "Use a recorder on the vehicle GameObject and leave its World empty to infer the link.");
                    }
                }
            }

            foreach (NetPhysicsWorld world in context.Behaviours.OfType<NetPhysicsWorld>())
            {
                Vector3 extent = world.StateBoundsMax - world.StateBoundsMin;
                if (!(extent.x > 0f && extent.y > 0f && extent.z > 0f) ||
                    float.IsInfinity(extent.x) || float.IsInfinity(extent.y) || float.IsInfinity(extent.z))
                    yield return Issue(world, "Invalid physics state bounds",
                        "Set finite world-relative minima and maxima with positive extent on all three axes.");
                if (world.TickRate < 1 || world.TickRate > NetPhysicsWorld.MaximumTickRate || world.MaxTicksPerFrame < 1)
                    yield return Issue(world, "Invalid physics tick settings",
                        $"Use a tick rate from 1 to {NetPhysicsWorld.MaximumTickRate} and at least one tick per step.");
            }
        }

        [MenuItem("CONTEXT/NetPhysicsWorld/Assign Stable Entity IDs")]
        private static void AssignStableIds(MenuCommand command)
        {
            var world = (NetPhysicsWorld)command.context;
            int count = AssignStableIds(world);
            Debug.Log($"[CE.NetPhysics] Assigned {count} stable IDs in '{world.name}'.", world);
        }

        private static int AssignStableIds(NetPhysicsWorld world)
        {
            if (world == null || !world.gameObject.scene.IsValid())
                return 0;

            var entities = world.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<NetPhysicsEntity>(true))
                .Where(entity => FindWorld(entity) == world).ToArray();
            var used = new HashSet<int>(entities.Where(entity => entity.HasExplicitEntityId).Select(entity => entity.EntityId));
            int candidate = 0;
            int count = 0;
            foreach (NetPhysicsEntity entity in entities)
            {
                if (entity.HasExplicitEntityId)
                    continue;
                while (used.Contains(candidate))
                    candidate++;
                if (candidate > NetPhysicsEntity.MaxEntityId)
                    break;

                Undo.RecordObject(entity, "Assign NetPhysics Entity ID");
                var serialized = new SerializedObject(entity);
                serialized.FindProperty("_entityId").intValue = candidate++;
                serialized.ApplyModifiedProperties();
                PrefabUtility.RecordPrefabInstancePropertyModifications(entity);
                UdonSharpEditorUtility.CopyProxyToUdon(entity);
                count++;
            }
            if (count > 0)
                EditorSceneManager.MarkSceneDirty(world.gameObject.scene);
            return count;
        }

        private static NetPhysicsWorld FindWorld(NetPhysicsEntity entity)
        {
            return entity.World != null ? entity.World : entity.GetComponentInParent<NetPhysicsWorld>(true);
        }

        private static bool AddRecorder(NetVehicle vehicle)
        {
            if (vehicle == null || vehicle.GetComponent<InputRecorder>() != null)
                return false;
            if (vehicle.gameObject.AddUdonSharpComponent<InputRecorder>() == null)
                return false;
            if (FindNetworkIds(new[] { vehicle }).TryGetValue(vehicle.gameObject, out var identity))
                UpdateNetworkId(identity.Container, identity.Pair);
            return true;
        }

        private static Dictionary<GameObject, (Component Container, NetworkIDPair Pair)> FindNetworkIds(NetPhysicsEntity[] entities)
        {
            var result = new Dictionary<GameObject, (Component, NetworkIDPair)>();
            foreach (var scene in entities.Select(entity => entity.gameObject.scene).Distinct())
            {
                if (!scene.IsValid())
                    continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                foreach (var container in root.GetComponentsInChildren<INetworkIDContainer>(true))
                foreach (NetworkIDPair pair in container.NetworkIDCollection)
                {
                    if (pair.gameObject != null)
                        result[pair.gameObject] = ((Component)container, pair);
                }
            }
            return result;
        }

        private static bool UpdateNetworkId(Component container, NetworkIDPair pair)
        {
            if (container == null || pair.gameObject == null)
                return false;
            Undo.RecordObject(container, "Update VRChat Network ID Components");
            pair.SerializedTypeNames = NetworkIDAssignment.GetSerializedTypes(pair.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(container);
            EditorSceneManager.MarkSceneDirty(container.gameObject.scene);
            return true;
        }

        private ValidationIssue Issue(Component component, string message, string details, Func<bool> fix = null)
        {
            var issue = ValidationIssue.Error(Name, message, details);
            issue.Context = component;
            issue.AutoFix = fix;
            return issue;
        }
    }
}
