using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.UI;

public sealed class RelayLobbyManager : MonoBehaviour
{
    private const string RelayJoinCodeKey = "relayJoinCode";
    
    [Header("Networking")]
    [SerializeField] private NetworkManager networkManager;
    [SerializeField] private UnityTransport unityTransport;
    [SerializeField, Min(2)] private int maxPlayers = 4;
    [SerializeField, Min(5f)] private float heartbeatInterval = 15f;
    
    [Header("Host UI")]
    [SerializeField] private Button createLobbyButton;
    [SerializeField] private TMP_Text lobbyCodeText;
    [SerializeField] private Button copyLobbyCodeButton;
    
    [Header("Join UI")]
    [SerializeField] private LobbyCodeInput lobbyCodeInput;
    [SerializeField] private Button joinLobbyButton;
    
    [Header("Feedback")]
    [SerializeField] private TMP_Text statusText;

    private Lobby currentLobby;
    private Coroutine heartbeatCoroutine;
    private bool isBusy;
    
    
    private void Awake()
    {
        if (networkManager == null)
            networkManager = GetComponent<NetworkManager>();

        if (unityTransport == null && networkManager != null)
            unityTransport = networkManager.GetComponent<UnityTransport>();

        createLobbyButton?.onClick.AddListener(CreatePrivateLobby);
        copyLobbyCodeButton?.onClick.AddListener(CopyLobbyCode);
        joinLobbyButton?.onClick.AddListener(JoinLobbyFromCodeFields);

        if (networkManager != null)
        {
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        SetStatus("Not connected");
    }

    private void OnDestroy()
    {
        createLobbyButton?.onClick.RemoveListener(CreatePrivateLobby);
        copyLobbyCodeButton?.onClick.RemoveListener(CopyLobbyCode);
        joinLobbyButton?.onClick.RemoveListener(JoinLobbyFromCodeFields);

        if (networkManager != null)
        {
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        if (heartbeatCoroutine != null)
            StopCoroutine(heartbeatCoroutine);
    }

    public async void CreatePrivateLobby()
    {
        if (isBusy || networkManager == null || unityTransport == null)
        {
            SetStatus("NetworkManager or UnityTransport is missing.");
            return;
        }

        try
        {
            SetBusy(true);
            SetStatus("Creating lobby...");

            await EnsureSignedIn();

            Allocation allocation = await RelayService.Instance
                .CreateAllocationAsync(maxPlayers - 1);

            string relayJoinCode = await RelayService.Instance
                .GetJoinCodeAsync(allocation.AllocationId);

            unityTransport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(allocation, "dtls"));

            if (!networkManager.StartHost())
                throw new Exception("Could not start the host.");

            var lobbyData = new Dictionary<string, DataObject>
            {
                {
                    RelayJoinCodeKey,
                    new DataObject(
                        DataObject.VisibilityOptions.Member,
                        relayJoinCode)
                }
            };

            currentLobby = await LobbyService.Instance.CreateLobbyAsync(
                "Buddle Lobby",
                maxPlayers,
                new CreateLobbyOptions
                {
                    IsPrivate = true,
                    Data = lobbyData
                });

            if (lobbyCodeText != null)
                lobbyCodeText.text = currentLobby.LobbyCode;

            SetStatus("Lobby created. Share the code!");
            heartbeatCoroutine = StartCoroutine(HeartbeatLoop());
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            if (networkManager.IsListening)
                networkManager.Shutdown();

            SetStatus("Could not create lobby.");
        }
        finally
        {
            SetBusy(false);
        }
    }

    public async void JoinLobbyFromCodeFields()
    {
        if (lobbyCodeInput == null)
        {
            SetStatus("Lobby code input is missing.");
            return;
        }

        await JoinLobbyAsync(lobbyCodeInput.GetCode());
    }

    public async Task JoinLobbyAsync(string lobbyCode)
    {
        if (isBusy || networkManager == null || unityTransport == null)
        {
            SetStatus("NetworkManager or UnityTransport is missing.");
            return;
        }

        try
        {
            SetBusy(true);

            lobbyCode = lobbyCode.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(lobbyCode))
                throw new Exception("Enter a lobby code.");

            SetStatus("Joining lobby...");
            await EnsureSignedIn();

            currentLobby = await LobbyService.Instance
                .JoinLobbyByCodeAsync(lobbyCode);

            if (!currentLobby.Data.TryGetValue(
                    RelayJoinCodeKey,
                    out DataObject relayData))
            {
                throw new Exception("Lobby has no Relay connection data.");
            }

            JoinAllocation allocation = await RelayService.Instance
                .JoinAllocationAsync(relayData.Value);

            unityTransport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(allocation, "dtls"));

            if (!networkManager.StartClient())
                throw new Exception("Could not start the client.");

            SetStatus("Connecting...");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            SetStatus("Could not join lobby. Check the code.");
        }
        finally
        {
            SetBusy(false);
        }
    }

    public void CopyLobbyCode()
    {
        if (currentLobby == null)
        {
            SetStatus("Create a lobby first.");
            return;
        }

        GUIUtility.systemCopyBuffer = currentLobby.LobbyCode;
        SetStatus("Lobby code copied!");
    }

    private async Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
            await UnityServices.InitializeAsync();

        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    private IEnumerator HeartbeatLoop()
    {
        var wait = new WaitForSecondsRealtime(heartbeatInterval);

        while (currentLobby != null && networkManager != null &&
               networkManager.IsHost)
        {
            yield return wait;

            Task heartbeatTask = LobbyService.Instance
                .SendHeartbeatPingAsync(currentLobby.Id);

            while (!heartbeatTask.IsCompleted)
                yield return null;

            if (heartbeatTask.IsFaulted)
                Debug.LogWarning("Lobby heartbeat failed.");
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        SetStatus(clientId == NetworkManager.ServerClientId
            ? "Host started!"
            : "Player joined!");
    }

    private void OnClientDisconnected(ulong clientId)
    {
        SetStatus("A player disconnected.");
    }

    private void SetBusy(bool busy)
    {
        isBusy = busy;

        if (createLobbyButton != null)
            createLobbyButton.interactable = !busy;

        if (joinLobbyButton != null)
            joinLobbyButton.interactable = !busy;
    }

    private void SetStatus(string message)
    {
        Debug.Log(message);

        if (statusText != null)
            statusText.text = message;
    }
}
