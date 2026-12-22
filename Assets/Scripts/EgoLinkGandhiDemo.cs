using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yvonta;

// Demo: log in as a normal user and talk with Gandhi.
//
// Drop this file in Assets/, hang it on an empty GameObject,
// fill the fields in the Inspector, press Play. The flow is:
//   1. Login on the Yvonta API (EgoLinkSession) - a failure
//      here stops everything with the API's code and message.
//   2. Look up the persona (EgoLinkPersona) so a wrong name
//      or a wrong Api-Token surfaces before any voice work.
//   3. Connect EgoLinkSocketStream to Axon; the socket sends
//      the hello (apiToken + userId) first, Axon answers
//      with a welcome.
//   4. Hold the Praat button (or Space) and speak; Gandhi's
//      answers arrive as voice through the socket's audio
//      path and as text in the subtitle label.
// The socket component is added to this GameObject by the
// demo itself when it is not already there.
public class EgoLinkGandhiDemo : MonoBehaviour
{
    [Header("Yvonta API - log in as a regular user")]
    [SerializeField] private string endpoint = "https://api.yvonta.ai/appapi/v2";
    [SerializeField] private string apiToken = "";
    [SerializeField] private string email = "marlon@yvonta.com";
    [SerializeField] private string password = "";
    [SerializeField] private string personaName = "Mahatma Gandhi";

    [Header("Axon - the voice connection")]
    [SerializeField] private string axonUrl = "ws://axon.yvonta.ai";
    [SerializeField] private string userId = "";

    [Header("Scene (can be left empty, except for the labels and buttons)")]
    [SerializeField] private EgoLinkSocketStream socketStream;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private Button connectButton;
    [SerializeField] private Button disconnectButton;
    [SerializeField] private Button talkButton;

    private EgoLinkJsonRpcClient rpc;
    private EgoLinkSession session;
    private bool loggedIn;
    private bool connecting;
    private bool talking;
    private string status = "";

    private void Start()
    {
        if (socketStream == null)
        {
            socketStream = GetComponent<EgoLinkSocketStream>();
            if (socketStream == null)
            {
                socketStream = gameObject.AddComponent<EgoLinkSocketStream>();
            }
        }

        socketStream.OnWelcomeReceived += OnWelcome;
        socketStream.OnServerErrorReceived += OnServerError;
        socketStream.OnChatMessageReceived += OnChatMessage;

        if (connectButton != null)
        {
            connectButton.onClick.AddListener(OnConnectClicked);
        }
        if (disconnectButton != null)
        {
            disconnectButton.onClick.AddListener(OnDisconnectClicked);
        }
        if (talkButton != null)
        {
            AddHoldHandlers(talkButton, StartTalk, StopTalk);
        }

        // Space is push-to-talk here, but Unity also treats
        // Space as "submit" for whichever button was clicked
        // last. After clicking Verbinden that would fire
        // OnConnectClicked again mid-speech: a fresh login
        // and a second hello while the first session is
        // still in Axon (409). Keyboard navigation off on
        // all three buttons keeps Space ours alone.
        foreach (Button button in new[] { connectButton, disconnectButton, talkButton })
        {
            if (button != null)
            {
                Navigation navigation = button.navigation;
                navigation.mode = Navigation.Mode.None;
                button.navigation = navigation;
            }
        }

        SetStatus("Fill in the fields and click Connect.");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space))
        {
            StartTalk();
        }
        if (Input.GetKeyUp(KeyCode.Space))
        {
            StopTalk();
        }
    }

    private async void OnConnectClicked()
    {
        // A second click (or a stray Space-submit) while a
        // login is running or the welcome is already in
        // must not start over: reconnecting closes the live
        // socket and the new hello can collide with the old
        // session in Axon.
        if (connecting || (socketStream != null && socketStream.IsWelcomed))
        {
            return;
        }

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        if (string.IsNullOrEmpty(apiToken) || string.IsNullOrEmpty(email)
            || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(userId))
        {
            SetStatus("First, enter the apiToken, email, password, and userId in the Inspector.");
            return;
        }

        connecting = true;
        try
        {
            SetStatus("Inloggen op de API...");
            rpc = new EgoLinkJsonRpcClient(endpoint, apiToken);
            session = new EgoLinkSession(rpc);

            var login = await session.LoginAsync(email, password);
            if (login.code != 0)
            {
                SetStatus($"Login failed: code {login.code} ({login.message}). Stop.");
                return;
            }

            loggedIn = true;
            string naam = login.data != null ? login.data.name : email;
            SetStatus($"Logged in as {name}. Looking up persona {personaName}...");

            var persona = await new EgoLinkPersona(rpc).GetPersonaAsync(personaName, "", "", "");
            if (persona.code != 0 || persona.data == null)
            {
                SetStatus($"Persona not found: code {persona.code} ({persona.message}). Aborting – is the name correct, and does the API token belong to the maintainer of {personaName}?");
                return;
            }

            SetStatus($"Persona found: {persona.data.name} ({persona.data.role}). Connecting to Axon...");
            socketStream.ServerUrl = axonUrl;
            socketStream.ApiToken = apiToken;
            socketStream.UserId = userId;
            socketStream.Connect();
        }
        catch (Exception ex)
        {
            // Connection refused here usually means the API is
            // not running, or not on the port in the endpoint.
            SetStatus("Fout: " + ex.Message);
        }
        finally
        {
            connecting = false;
        }
    }

    private void OnDisconnectClicked()
    {
        StopTalk();
        if (socketStream != null)
        {
            socketStream.Disconnect();
        }
        if (session != null && loggedIn)
        {
            _ = session.LogoutAsync();
        }

        loggedIn = false;
        SetStatus("Connection lost.");
    }

    private void OnWelcome(AxonWelcome welcome)
    {
        SetStatus($"Connected to Axon: you are participant {welcome.participant} in world {welcome.worldid}. {personaName} is in this world – hold down Talk (or the spacebar) and speak.");
    }

    private void OnServerError(int code, string message)
    {
        // The readable form of a refused hello: 400 = hello
        // rejected (credentials too short), 409 = this user
        // is already connected (an old session still open),
        // anything else is the API's resolve code.
        SetStatus($"Axon refused the connection: code {code} ({message}). Please check the userId and ensure that this user is not already connected.");
    }

    private void OnChatMessage(string text)
    {
        if (subtitleText != null)
        {
            subtitleText.text = text;
        }
    }

    private void StartTalk()
    {
        if (talking || socketStream == null || !socketStream.IsWelcomed)
        {
            return;
        }

        talking = true;
        socketStream.StartMicrophone();
        SetStatus("You are speaking... release to stop.");
    }

    private void StopTalk()
    {
        if (!talking)
        {
            return;
        }

        talking = false;
        // StopMicrophone sends the end-of-stream package, so
        // Axon finalises the utterance and Gandhi can answer.
        socketStream.StopMicrophone();
        if (socketStream.IsWelcomed)
        {
            SetStatus($"{personaName} is thinking...");
        }
    }

    private void SetStatus(string text)
    {
        status = text;
        Debug.Log("EgoLinkGandhiDemo: " + text);
        if (statusText != null)
        {
            statusText.text = text;
        }
    }

    private static void AddHoldHandlers(Button button, Action onDown, Action onUp)
    {
        var trigger = button.GetComponent<EventTrigger>();
        if (trigger == null)
        {
            trigger = button.gameObject.AddComponent<EventTrigger>();
        }

        var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        down.callback.AddListener(_ => onDown());
        trigger.triggers.Add(down);

        var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
        up.callback.AddListener(_ => onUp());
        trigger.triggers.Add(up);
    }

    private void OnDestroy()
    {
        if (socketStream != null)
        {
            socketStream.OnWelcomeReceived -= OnWelcome;
            socketStream.OnServerErrorReceived -= OnServerError;
            socketStream.OnChatMessageReceived -= OnChatMessage;
            if (socketStream.IsWelcomed)
            {
                socketStream.Disconnect();
            }
        }
    }
}
