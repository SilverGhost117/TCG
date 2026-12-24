using UnityEngine;

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// Thin Unity MonoBehaviour driver that pumps <see cref="INetworkMatchTransport"/> and ticks
    /// <see cref="PvpMatchSessionCoordinator"/> using integer milliseconds each frame.
    /// </summary>
    public sealed class PvpMatchBehaviour : MonoBehaviour
    {
        private PvpMatchSessionCoordinator _coordinator;
        private float _accumulatedSeconds;

        /// <summary>Gets the active session coordinator.</summary>
        public PvpMatchSessionCoordinator Coordinator => _coordinator;

        /// <summary>Binds a configured <see cref="PvpMatchSessionCoordinator"/> to this Unity lifecycle driver.</summary>
        public void Bind(PvpMatchSessionCoordinator coordinator)
        {
            _coordinator = coordinator;
            _accumulatedSeconds = 0f;
        }

        private void Update()
        {
            if (_coordinator == null)
            {
                return;
            }

            _coordinator.Transport.Pump();

            _accumulatedSeconds += Time.deltaTime;
            int wholeMs = (int)(_accumulatedSeconds * 1000f);
            if (wholeMs > 0)
            {
                _accumulatedSeconds -= wholeMs * 0.001f;
                _coordinator.Tick(wholeMs);
                _coordinator.Transport.Pump();
            }
        }

        private void OnDestroy()
        {
            if (_coordinator != null)
            {
                _coordinator.Dispose();
                _coordinator = null;
            }
        }
    }
}
