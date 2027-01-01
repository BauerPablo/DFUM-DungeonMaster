using UnityEngine;

namespace DaggerfallWorkshop.Game.Network
{
    /// <summary>
    /// The central Network Abstraction Layer (NAL) for DFU.
    /// This manager acts as the entry point and routing hub for all network synchronization.
    /// It remains agnostic of the underlying transport layer (Mirror, NGO, etc.).
    /// </summary>
    public class DFUNetworkManager : MonoBehaviour
    {
        // Singleton instance for easy access across DFU
        public static DFUNetworkManager Instance { get; private set; }

        /// <summary>
        /// Resolves the NAL DFUNetworkManager instance, auto-attaching to the active Mirror
        /// DaggerfallWorkshop.Game.Networking.DFUNetworkManager GameObject when present.
        /// </summary>
        public static DFUNetworkManager EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            DFUNetworkManager existing = FindObjectOfType<DFUNetworkManager>();
            if (existing != null)
            {
                Instance = existing;
                return Instance;
            }

            if (DaggerfallWorkshop.Game.Networking.DFUNetworkManager.Instance != null)
            {
                GameObject hostGo = DaggerfallWorkshop.Game.Networking.DFUNetworkManager.Instance.gameObject;
                DFUNetworkManager attached = hostGo.GetComponent<DFUNetworkManager>();
                if (attached == null)
                    attached = hostGo.AddComponent<DFUNetworkManager>();
                Instance = attached;
                return Instance;
            }

            return null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // Registry to track synchronized objects
        public DFUNetworkRegistry Registry { get; } = new DFUNetworkRegistry();

        // Placeholder for future Transport Layer implementation:
        // private ITransportLayer _transport;
        
        // This will eventually hold logic for:
        // 1. Initializing the transport layer.
        // 2. Routing serialized data from IDFU_NetworkObjects to the transport.
        // 3. Handling incoming network messages and routing them to the correct objects.
    }
}
