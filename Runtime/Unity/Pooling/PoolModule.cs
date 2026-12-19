using System;
using System.Collections.Generic;
using Tritone.Kernel;
using Tritone.Pooling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tritone.Unity.Pooling
{
    /// <summary>
    /// Provides lazy plain-object and Unity-prefab pools shared by the application.
    /// </summary>
    public sealed class PoolModule : ModuleBase, IPoolService
    {
        // Maps plain object types to their lazy pools.
        private readonly Dictionary<Type, IObjectPool> mObjectPools = new();

        // Keep each active rental and its owner together under a single identity key.
        private readonly Dictionary<object, (IObjectPool Pool, PoolScope Owner)> mActiveObjects =
            new(ReferenceComparer.Instance);

        // Maps prefab instance IDs to their lazy pools.
        private readonly Dictionary<int, PrefabPool> mPrefabPools = new();

        private readonly Dictionary<object, (PrefabPool Pool, PoolScope Owner, PooledPrefabInstance Instance)> mActivePrefabs =
            new(ReferenceComparer.Instance);

        // Stores initial storage reserved by every lazy pool.
        private readonly int mDefaultCapacity;

        // Stores the maximum inactive objects retained by every lazy pool.
        private readonly int mDefaultMaxCapacity;

        // Stores the hidden parent for inactive Unity objects.
        private Transform mStorageRoot;

        // Indicates whether this module has permanently stopped.
        private bool mStopped;

        /// <summary>
        /// Initializes shared lazy pools with default capacity limits.
        /// </summary>
        public PoolModule(int defaultCapacity = 8, int defaultMaxCapacity = 128)
        {
            if (defaultCapacity < 0)
                throw new ArgumentOutOfRangeException(nameof(defaultCapacity));
            if (defaultMaxCapacity < 1 || defaultMaxCapacity < defaultCapacity)
                throw new ArgumentOutOfRangeException(nameof(defaultMaxCapacity));

            mDefaultCapacity    = defaultCapacity;
            mDefaultMaxCapacity = defaultMaxCapacity;
        }

        /// <summary>
        /// Registers pool access and creates inactive Unity storage.
        /// </summary>
        protected override void OnConfigure(IServiceRegistry services)
        {
            var storageObject = new GameObject("Tritone.Pools");
            storageObject.SetActive(false);
            if (Application.isPlaying)
                Object.DontDestroyOnLoad(storageObject);
            mStorageRoot = storageObject.transform;
            services.AddSingleton<IPoolService>(this);
        }

        /// <inheritdoc />
        public IPoolScope CreateScope()
        {
            if (mStopped)
                throw new InvalidOperationException("Pool scopes cannot be created after the pool module has stopped.");
            return new PoolScope(this);
        }

        /// <summary>
        /// Rents one plain object for a specific ownership scope.
        /// </summary>
        internal T Rent<T>(PoolScope owner) where T : class, new()
        {
            ThrowIfStopped();
            var objectType = typeof(T);
            if (!mObjectPools.TryGetValue(objectType, out var pool))
            {
                pool = new ObjectPool<T>(mDefaultCapacity, mDefaultMaxCapacity);
                mObjectPools.Add(objectType, pool);
            }

            var instance = (T)pool.Rent();
            if (mStopped || owner.IsDisposed)
            {
                pool.Return(instance);
                throw new ObjectDisposedException(nameof(PoolScope));
            }
            mActiveObjects.Add(instance, (pool, owner));
            owner.Track(instance);
            return instance;
        }

        /// <summary>
        /// Returns one plain object owned by the supplied scope.
        /// </summary>
        internal bool Return(PoolScope owner, object instance)
        {
            if (mStopped || instance == null ||
                !mActiveObjects.TryGetValue(instance, out var rental) ||
                !ReferenceEquals(owner, rental.Owner))
                return false;

            owner.Untrack(instance);
            mActiveObjects.Remove(instance);
            rental.Pool.Return(instance);
            return true;
        }

        /// <summary>
        /// Spawns one Unity prefab for a specific ownership scope.
        /// </summary>
        internal T Spawn<T>(PoolScope owner, T prefab, object parent) where T : class
        {
            ThrowIfStopped();
            if (prefab is not Object unityPrefab || unityPrefab == null)
                throw new ArgumentException("Spawn requires a Unity GameObject or Component prefab.", nameof(prefab));
            if (unityPrefab is not GameObject && unityPrefab is not Component)
                throw new ArgumentException("Spawn supports only GameObject and Component prefabs.", nameof(prefab));
            if (parent != null && parent is not Transform)
                throw new ArgumentException("A prefab parent must be a Unity Transform.", nameof(parent));

            var prefabId = unityPrefab.GetInstanceID();
            if (!mPrefabPools.TryGetValue(prefabId, out var pool))
            {
                pool = new PrefabPool(unityPrefab,
                                      mStorageRoot,
                                      mDefaultCapacity,
                                      mDefaultMaxCapacity);
                mPrefabPools.Add(prefabId, pool);
            }
            else if (pool.Prefab != unityPrefab)
                throw new InvalidOperationException("A Unity instance ID collision was detected between prefab pools.");

            var pooledInstance = pool.Spawn(parent as Transform);
            if (mStopped || owner.IsDisposed)
            {
                if (mStopped)
                    UnityObjectUtility.Destroy(pooledInstance.GameObject);
                else
                    pool.Despawn(pooledInstance);
                throw new ObjectDisposedException(nameof(PoolScope));
            }
            var instance = (T)pooledInstance.Value;
            mActivePrefabs.Add(instance, (pool, owner, pooledInstance));
            owner.Track(instance);
            return instance;
        }

        /// <summary>
        /// Returns one Unity object owned by the supplied scope.
        /// </summary>
        internal bool Despawn(PoolScope owner, object instance)
        {
            if (mStopped || instance == null ||
                !mActivePrefabs.TryGetValue(instance, out var rental) ||
                !ReferenceEquals(owner, rental.Owner))
                return false;

            owner.Untrack(instance);
            mActivePrefabs.Remove(instance);
            if (rental.Instance.GameObject != null)
                rental.Pool.Despawn(rental.Instance);
            return true;
        }

        /// <summary>
        /// Returns one object without requiring the scope to know its pool category.
        /// </summary>
        internal void ReturnOwned(PoolScope owner, object instance)
        {
            if (!Return(owner, instance) && !Despawn(owner, instance))
                owner.Untrack(instance);
        }

        private void ThrowIfStopped()
        {
            if (mStopped)
                throw new ObjectDisposedException(nameof(PoolModule));
        }

        /// <summary>
        /// Releases every active and inactive pooled object.
        /// </summary>
        protected override void OnStop()
        {
            mStopped = true;
            CleanupErrors errors = default;

            foreach (var rental in mActivePrefabs.Values)
            {
                var instance = rental.Instance;
                rental.Owner.Untrack(instance.Value);
                if (instance.GameObject == null)
                    continue;
                try
                {
                    instance.NotifyDespawn();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
                UnityObjectUtility.Destroy(instance.GameObject);
            }
            foreach (var pair in mPrefabPools)
                pair.Value.Clear();
            foreach (var pair in mActiveObjects)
            {
                pair.Value.Owner.Untrack(pair.Key);
                try
                {
                    if (pair.Key is IPoolable poolable)
                        poolable.OnDespawn();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
            foreach (var pair in mObjectPools)
                pair.Value.Clear();

            mActivePrefabs.Clear();
            mPrefabPools.Clear();
            mActiveObjects.Clear();
            mObjectPools.Clear();

            if (mStorageRoot != null)
                UnityObjectUtility.Destroy(mStorageRoot.gameObject);
            mStorageRoot = null;
            errors.ThrowIfAny();
        }
    }
}
