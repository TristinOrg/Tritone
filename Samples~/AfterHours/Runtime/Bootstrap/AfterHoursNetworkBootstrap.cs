using AfterHours.Generated.Network;
using Tritone.Kernel;
using Tritone.Messaging;
using Tritone.Networking;
using UnityEngine;
using static AfterHours.Models.AfterHoursFeatureCatalog;

namespace AfterHours.Bootstrap
{
    /// <summary>Optional network scene that sends one generated message without starting the RPG.</summary>
    public sealed class AfterHoursNetworkBootstrap : AfterHoursOptionalProfileBootstrap
    {
        private static int sPingNonce;
        [SerializeField] private bool mObserveProtocol;
        private INetworkService mNetwork;
        private INetworkScope mMessages;
        private int mGeneration;
        private bool mResetting;
        private bool mObservingConnection;

        public bool ObservesProtocol => mObserveProtocol;
        protected override string LabId => mObserveProtocol ? "protocol-handshake-reconnect" : "NetworkDesk";

        protected override void Awake()
        {
            base.Awake();
            mNetwork = Application.Services.GetRequired<INetworkService>();
            if (mObserveProtocol)
                mNetwork.StateChanged += ShowConnectionState;
            else
            {
                mMessages = mNetwork.CreateScope();
                mMessages.Bind<CaseStatus>(message =>
                {
                    SetVisualStage(1);
                    SetVisualValue(message.State);
                    SetResult(string.Format(Localize("Received {0} for case {1}.", "已收到案件 {1} 的回复 {0}。",
                                                     "ケース {1} の応答 {0} を受信しました。"), message.State, message.CaseId));
                });
            }
        }

        protected override void ConfigureProfile(GameApplicationBuilder builder)
        {
            var serializer = new MessageSerializer();
            NetworkMessages.Register(serializer);
            var options = new NetworkSessionOptions()
                .UseProtocolHandshake(NetworkMessages.Protocol, 5d)
                .UseHeartbeat<NightPing, NightPong>(() => new NightPing { Nonce = ++sPingNonce }, 3d, 9d)
                .UseReconnect(4, 1d, 1.8d, 8d);
            builder.UseTcpNetwork(serializer, maximumFrameSize: 1024 * 1024, options: options);
        }

        protected override async void RunProbe()
        {
            if (mResetting)
                return;
            var generation = mGeneration;
            try
            {
                if (mNetwork.State is ENetworkState.Handshaking or ENetworkState.Connecting or ENetworkState.Reconnecting)
                    return;
                mObservingConnection = mObserveProtocol;
                if (mNetwork.State != ENetworkState.Connected)
                    await mNetwork.ConnectAsync("127.0.0.1", 27831);
                if (generation != mGeneration)
                    return;
                if (mObserveProtocol)
                    return; // Only the Connected state confirms that the handshake succeeded.

                SetResult(Localize("Sent a generated CaseStatus message. Waiting for the relay acknowledgement.",
                                   "已发送 CaseStatus 消息，正在等待中继回复。", "CaseStatus を送信しました。応答を待っています。"));
                SetVisualStage(0);
                SetVisualValue("CaseStatus");
                await mNetwork.SendAsync(new CaseStatus { CaseId = "last-stop", State = "SAMPLE_REQUEST" });
            }
            catch (System.Exception exception)
            {
                if (generation != mGeneration)
                    return;
                SetResult(Localize("OFFLINE / Start the optional local relay, then retry.",
                                   "连接失败，请启动本地中继后重试。", "接続できません。中継サーバーを起動して再試行してください。")
                          + "\n" + exception.Message);
            }
        }

        protected override async void ResetProbe()
        {
            if (mResetting)
                return;
            mObservingConnection = false;
            mResetting = true;
            mGeneration++;
            try
            {
                await mNetwork.DisconnectAsync();
                ResetVisual();
            }
            catch (System.Exception exception)
            {
                SetResult(exception.Message);
            }
            finally
            {
                mResetting = false;
            }
        }

        private void ShowConnectionState(ENetworkState state)
        {
            if (!mObservingConnection)
                return;

            SetVisualStage(state switch
            {
                ENetworkState.Connected => 2,
                ENetworkState.Connecting or ENetworkState.Handshaking or ENetworkState.Reconnecting => 1,
                _ => 0
            });
            SetVisualValue(state.ToString());
            SetResult(state == ENetworkState.Connected
                ? Localize("Protocol accepted. Stop the relay to observe reconnection, then restart it.",
                           "握手成功。停止中继服务可观察重连，随后重启服务。",
                           "接続しました。中継サーバーを停止して再接続を確認し、再起動してください。")
                : Localize("Connection state / ", "连接状态 / ", "接続状態 / ") + state);
        }

        protected override void OnDestroy()
        {
            mGeneration++;
            if (mNetwork != null)
                mNetwork.StateChanged -= ShowConnectionState;
            mMessages?.Dispose();
            base.OnDestroy();
        }
    }
}
