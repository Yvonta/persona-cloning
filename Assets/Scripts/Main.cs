using System;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using GLTFast;
using Yvonta;
using TMPro;


public class Main : MonoBehaviour
{
    [Header("UI Canvas")]
    [SerializeField] private GameObject canvasObj;

    [Header("Server Endpoints")]
    [SerializeField] private string jsonRpcUrl = "https://yvonta.com/appapi/v2/xbot.php";
    [SerializeField] private string avatarGenUrl = "https://yvonta.com/appapi/v2/avatargen.php";
    [SerializeField] private string clothingUrl = "https://yvonta.com/appapi/v2/clothing.php";
    [SerializeField] private string hairUrl = "https://yvonta.com/appapi/v2/hair.php";
    [SerializeField] private string sttUrl = "https://yvonta.com/appapi/v2/stt.php";
    [SerializeField] private string llmUrl = "https://yvonta.com/appapi/v2/llm.php";
    [SerializeField] private string voiceCloningUrl = "https://yvonta.com/appapi/v2/voicecloning.php";

    [Header("Server API Token")]
    [SerializeField] private string apiToken = "oauth__eng40xZbHoD3ioJVcKtfpejU5DuslXco";

    [Header("Avatar Generation Parameters")]
    [SerializeField] private string faceImagePath = "Assets/Faces/dirkjan.jpg";
    [SerializeField] private float gender = 1.0f;
    [SerializeField] private float age = 0.8f;
    [SerializeField] private float weight = 0.2f;

    [Header("Customization Assets")]
    [SerializeField] private string clothingName = "green_tomato_rei_ayanami";
    [SerializeField] private string hairName = "o4saken_long01";

    [Header("Build Shader Fix")]
    [Tooltip("Drag Universal Render Pipeline/Lit or Standard shader here in the Inspector")]
    [SerializeField] private Shader fallbackShader;

    private EgoLinkAvatar _player;
    private EgoLinkPersona _persona;

    private AudioMic audioMic;

    private EgoLinkJsonRpcClient _rpcClient;
    public static EgoLinkTTSStreaming ttsStreamer;
    private UiVoiceCloning uiVoiceCloning;
    private UITextToSpeechDialog uiTextToSpeechDialog;

    private UserStatsResult _userstats;

    private void Update()
    {
        audioMic?.Update();
        UpdateAutoMic();
    }

    public void HandleWavData(AudioClip myAudioClip)
    {
        Debug.Log($"Received AudioClip '{myAudioClip.name}' (Length: {myAudioClip.length:F2}s, Frequency: {myAudioClip.frequency}Hz) via callback.");

        if (uiTextToSpeechDialog != null)
        {
            uiTextToSpeechDialog.SetStatusMessage("Transcribing audio...");
        }

        EgoLinkSTT client = new EgoLinkSTT(
            apiToken,
            sttUrl,
            "auto",
            "large",
            280,
            this
        );

        client.SendAudioClipForTranscription(
            myAudioClip,
            onSuccess: (text) => {
                Debug.Log($"Transcribed: {text}");
                if (uiTextToSpeechDialog != null)
                {
                    uiTextToSpeechDialog.SetStatusMessage(string.Empty);
                }
                SendTextToLLM(text);
            },
            onError: (err) => {
                Debug.LogError($"STT Error: {err}");
                if (uiTextToSpeechDialog != null)
                {
                    uiTextToSpeechDialog.SetStatusMessage($"STT Error: {err}");
                }
            }
        );
    }

    private async Task SendTextToLLM(string text)
    {
        if (!string.IsNullOrEmpty(llmUrl))
        {
            try
            {
                var location = "At my home.";
                var clothing = "In my casual clothes.";
                var conversationpartner = "Dirk Jan Buter";

                //_persona = new EgoLinkPersona(_rpcClient);
                //PersonaResult _personaResult = await _persona.GetPersonaAsync("Dirk Jan Buter", location, clothing, conversationpartner); // 8 = Dirk Jan Buter
                //if(_personaResult.code == 0)
                //{ 
                    //Debug.Log(_personaResult.data.role);    


                    EgoLinkLLMStreaming llmStreamer = GetComponent<EgoLinkLLMStreaming>();
                    if (llmStreamer == null)
                    {
                        llmStreamer = gameObject.AddComponent<EgoLinkLLMStreaming>();
                    }   
                    llmStreamer.Initialize(apiToken);
                    llmStreamer.AddPersonaVar("location", location);
                    llmStreamer.AddPersonaVar("clothing", clothing);
                    llmStreamer.AddPersonaVar("conversationpartner", conversationpartner);
                    llmStreamer.SetPersonaName("Zwartje");
                    ttsStreamer.SetVoice("Dirk Jan");

                    llmStreamer.RequestStream(
                        text,
                        ttsStreamer.AddSentence,
                        llmUrl
                    );
                //}
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[EgoLinkCompletions] Failed to send prompt: {ex.Message}");
            }
        }
    }

    private void Awake()
    {
        ttsStreamer = GetComponent<EgoLinkTTSStreaming>();
        if (ttsStreamer == null)
        {
            ttsStreamer = gameObject.AddComponent<EgoLinkTTSStreaming>();
        }

        uiTextToSpeechDialog = GetComponent<UITextToSpeechDialog>();
        if (uiTextToSpeechDialog == null)
        {
            uiTextToSpeechDialog = gameObject.AddComponent<UITextToSpeechDialog>();
        }

        EgoLinkSubtitles.Initialize();

        // 1. Locate or create Canvas
        GameObject canvasObj = GameObject.Find("GeneratedCanvas");
        if (canvasObj == null)
        {
            Canvas existingCanvas = FindFirstObjectByType<Canvas>();
            if (existingCanvas != null)
            {
                canvasObj = existingCanvas.gameObject;
            }
            else
            {
                canvasObj = new GameObject("GeneratedCanvas");
                Canvas canvas = canvasObj.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvasObj.AddComponent<CanvasScaler>();
                canvasObj.AddComponent<GraphicRaycaster>();
            }
        }

        // Configure options
        var options = new List<UISettingsDialog.SettingsOption>
        {
            new UISettingsDialog.SettingsOption("Clone Voice", () => {
                Debug.Log("Clone Voice Clicked");
                
                if (uiVoiceCloning == null)
                {
                    uiVoiceCloning = canvasObj.GetComponentInChildren<UiVoiceCloning>(true);
                    if (uiVoiceCloning == null)
                    {
                        uiVoiceCloning = canvasObj.AddComponent<UiVoiceCloning>();
                        uiVoiceCloning.BuildUI(canvasObj.transform);
                    }
                }

                uiVoiceCloning.OnAudioRecorded -= HandleVoiceCloningRecorded;
                uiVoiceCloning.OnAudioRecorded += HandleVoiceCloningRecorded;
                uiVoiceCloning.SetVisible(true);
            }),
            new UISettingsDialog.SettingsOption("Clone Avatar", () => {
                Debug.Log("Clone Avatar Clicked");
            }),
            new UISettingsDialog.SettingsOption("Clone Persona", () => {
                Debug.Log("Clone Persona Clicked");
            })
        };

        uiTextToSpeechDialog.BuildUI(canvasObj.transform, options);
        uiTextToSpeechDialog.SetVisible(false);

        audioMic = new AudioMic(
            deviceName: null,
            sampleRate: 44100,
            maxRecordingLengthSeconds: 120,
            onAudioRecorded: HandleWavData
        );
    }

    private async void Start()
    {        
        bool islogin = false;

  
        _rpcClient = new EgoLinkJsonRpcClient(jsonRpcUrl, apiToken);
  
       
        ttsStreamer.Initialize(apiToken, 0.1f, 0.5f);
        

        await RunAvatarWorkflow();
  
  
  	StartAutoMic();      
    }
    
    private async void Stop()
    {
        StopBalanceUpdates();
    }

    private void OnEnable()
    {
        if (uiTextToSpeechDialog != null)
        {
            uiTextToSpeechDialog.OnTextSubmitted += HandleTTSDialogTextSubmitted;
            uiTextToSpeechDialog.OnVoiceInputStarted += HandleTTSVoiceStarted;
            uiTextToSpeechDialog.OnVoiceInputStopped += HandleTTSVoiceStopped;
        }

        if (uiVoiceCloning != null)
        {
            uiVoiceCloning.OnAudioRecorded += HandleVoiceCloningRecorded;
        }
    }

    private void OnDisable()
    {
        StopBalanceUpdates();

        if (uiTextToSpeechDialog != null)
        {
            uiTextToSpeechDialog.OnTextSubmitted -= HandleTTSDialogTextSubmitted;
            uiTextToSpeechDialog.OnVoiceInputStarted -= HandleTTSVoiceStarted;
            uiTextToSpeechDialog.OnVoiceInputStopped -= HandleTTSVoiceStopped;
        }

        if (uiVoiceCloning != null)
        {
            uiVoiceCloning.OnAudioRecorded -= HandleVoiceCloningRecorded;
        }
        
        OnDisableAutoMic();
    }


    private void StartBalanceUpdates()
    {
        StopBalanceUpdates();
        // Calls RefreshBalanceRoutine every 300 seconds (5 minutes), starting immediately (0s delay)
        InvokeRepeating(nameof(RefreshBalanceRoutine), 0f, 60f);
    }

    private void StopBalanceUpdates()
    {
        CancelInvoke(nameof(RefreshBalanceRoutine));
    }

    private async void RefreshBalanceRoutine()
    {
        await FetchAndUpdateBalance();
    }

    private async Task FetchAndUpdateBalance()
    {
        
    }

    private async void HandleVoiceCloningRecorded(byte[] audioBytes, string targetSentence, string voiceName)
    {
        if (uiVoiceCloning != null)
        {
            uiVoiceCloning.UpdateButtonText("Processing...");
            uiVoiceCloning.SetUploadButtonInteractable(false);
        }

        EgoLinkVoiceCloning cloner = new EgoLinkVoiceCloning();
        cloner.Initialize(apiToken, voiceCloningUrl);

        string response = await cloner.CloneVoiceAsync(audioBytes, "audio/wav", voiceName, "en");

        if (!string.IsNullOrEmpty(response))
        {
            Debug.Log($"[Main] Voice cloned successfully: {response}");
        }
        else
        {
            Debug.LogError("[Main] Voice cloning failed.");
        }

        if (uiVoiceCloning != null)
        {
            uiVoiceCloning.SetVisible(false);
            uiVoiceCloning.SetUploadButtonInteractable(true);
            uiVoiceCloning.UpdateButtonText("Start Recording");
            ttsStreamer.SetVoice(voiceName);
        }
    }

    private void HandleTTSDialogTextSubmitted(string text)
    {
        Debug.Log($"[Main] Text submitted from TTS Dialog: {text}");
        SendTextToLLM(text);

        if (uiTextToSpeechDialog != null)
        {
            uiTextToSpeechDialog.ClearInput();
        }
    }

    private void HandleTTSVoiceStarted()
    {
        if (audioMic != null)
        {
            audioMic.StartRecording();
        }
    }

    private void HandleTTSVoiceStopped()
    {
        if (audioMic != null)
        {
            audioMic.StopAndProcessRecording();
        }
    }

    private async Task RunAvatarWorkflow()
    {
        if (uiTextToSpeechDialog != null)
        {
            uiTextToSpeechDialog.gameObject.SetActive(true);
            uiTextToSpeechDialog.SetVisible(true);
        }

        _player = await LoadAndInitializeAvatar(
            0f, 0f, 0f,
            gender,
            faceImagePath,
            clothingName,
            hairName,
            Vector3.zero
        );
    }

    private async Task<EgoLinkAvatar> LoadAndInitializeAvatar(float x, float y, float z, float avatarGender, string avatarFaceImagePath, string targetClothing, string targetHair, Vector3 accessoryPositionOffset)
    {
    /*    EgoLinkAvatar avatar = new EgoLinkAvatar(avatarGenUrl, clothingUrl, hairUrl, session, _rpcClient);

        if (await avatar.TryLoadFromCache(targetClothing, targetHair, avatarGender, age, weight))
        {
            Debug.Log($"[Workflow] Loaded avatar setup from cache for position ({x},{y},{z}).");
        }
        else
        {
            string fullPath = Path.Combine(Application.streamingAssetsPath, avatarFaceImagePath);
            if (!File.Exists(fullPath))
            {
                fullPath = avatarFaceImagePath;
            }

            if (!File.Exists(fullPath))
            {
                Debug.LogError($"Face image file not found at: {fullPath}");
                return null;
            }

            byte[] imageBytes = File.ReadAllBytes(fullPath);

            Debug.Log($"Generating avatar via proxy for position ({x},{y},{z})...");
            await avatar.GenerateAvatarAsync(imageBytes, avatarGender, age, weight);
            
            Debug.Log($"Fitting clothing: {targetClothing}...");
            await avatar.FitClothingAsync(targetClothing);

            Debug.Log($"Fitting hair: {targetHair}...");
            await avatar.FitHairAsync(targetHair);
        }

        GameObject avatarObject = null;
        Transform mainArmatureRoot = null;

        if (avatar.AvatarGlbData != null)
        {
            Debug.Log($"Instantiating avatar at position ({x}, {y}, {z})...");

            Quaternion spawnRotation = Quaternion.Euler(0f, 180f, 0f);
            Vector3 spawnPosition = new Vector3(x, y, z);

            avatarObject = new GameObject($"EgoLinkAvatar_{avatar.AvatarId}");
            avatarObject.transform.position = spawnPosition;
            avatarObject.transform.rotation = spawnRotation;

            var gltfImport = new GltfImport();
            if (await gltfImport.Load(avatar.AvatarGlbData))
            {
                await gltfImport.InstantiateMainSceneAsync(avatarObject.transform);
                mainArmatureRoot = FindDeepChild(avatarObject.transform, "Hips") ?? avatarObject.transform;
            }

            async Task MergeAccessoryIntoAvatar(byte[] glbData)
            {
                if (glbData == null || mainArmatureRoot == null) return;

                var accImport = new GltfImport();
                if (await accImport.Load(glbData))
                {
                    var tempAccObj = new GameObject("TempAccessory");
                    await accImport.InstantiateMainSceneAsync(tempAccObj.transform);

                    SkinnedMeshRenderer[] accSmrs = tempAccObj.GetComponentsInChildren<SkinnedMeshRenderer>();
                    foreach (var accSmr in accSmrs)
                    {
                        accSmr.transform.SetParent(avatarObject.transform, true);
                        accSmr.transform.localPosition = accessoryPositionOffset;
                        accSmr.transform.localRotation = Quaternion.identity;
                        accSmr.transform.localScale = Vector3.one;

                        Transform[] mainBones = avatarObject.GetComponentsInChildren<Transform>();
                        Transform[] newBones = new Transform[accSmr.bones.Length];
                        
                        for (int i = 0; i < accSmr.bones.Length; i++)
                        {
                            if (accSmr.bones[i] != null)
                            {
                                foreach (var b in mainBones)
                                {
                                    if (b.name.Equals(accSmr.bones[i].name, System.StringComparison.OrdinalIgnoreCase))
                                    {
                                        newBones[i] = b;
                                        break;
                                    }
                                }
                                if (newBones[i] == null) newBones[i] = accSmr.bones[i];
                            }
                        }

                        accSmr.bones = newBones;
                        if (accSmr.rootBone != null)
                        {
                            foreach (var b in mainBones)
                            {
                                if (b.name.Equals(accSmr.rootBone.name, System.StringComparison.OrdinalIgnoreCase))
                                {
                                    accSmr.rootBone = b;
                                    break;
                                }
                            }
                        }
                    }

                    MeshRenderer[] accMrs = tempAccObj.GetComponentsInChildren<MeshRenderer>();
                    foreach (var mr in accMrs)
                    {
                        mr.transform.SetParent(avatarObject.transform, true);
                        mr.transform.localPosition = accessoryPositionOffset;
                        mr.transform.localRotation = Quaternion.identity;
                        mr.transform.localScale = Vector3.one;
                    }

                    if (tempAccObj != null)
                    {
                        Destroy(tempAccObj);
                    }
                }
            }

            foreach (var clothingItem in avatar.ClothingItems)
            {
                await MergeAccessoryIntoAvatar(clothingItem.GlbData);
            }

            if (avatar.HairGlbData != null)
            {
                await MergeAccessoryIntoAvatar(avatar.HairGlbData);
            }
        }

        if (avatarObject != null)
        {
            FixShaderOnLoadedModel(avatarObject);
            Debug.Log($"[Main] Avatar '{avatarObject.name}' successfully loaded at ({x}, {y}, {z}).");
        }

        if (uiLogin != null)
        {
            uiLogin.SetStatusMessage("Avatar loaded successfully!");
            uiLogin.SetInteractable(true);
        }

        return avatar;
*/
        return null;
    }

    private void FixShaderOnLoadedModel(GameObject loadedModel)
    {
        if (loadedModel == null) return;

        Shader targetShader = fallbackShader;

        if (targetShader == null)
        {
            GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            targetShader = tempCube.GetComponent<Renderer>().sharedMaterial.shader;
            Destroy(tempCube);
        }

        if (targetShader == null)
        {
            Debug.LogError("[Main] Failed to acquire a valid render shader for build!");
            return;
        }

        Renderer[] renderers = loadedModel.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer rend in renderers)
        {
            rend.enabled = true;

            foreach (Material mat in rend.materials)
            {
                if (mat == null) continue;

                Texture baseTex = mat.mainTexture ?? mat.GetTexture("_BaseMap") ?? mat.GetTexture("_MainTex");

                mat.shader = targetShader;

                if (baseTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
                }
            }
        }
    }

    private Transform FindDeepChild(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name.Equals(name, System.StringComparison.OrdinalIgnoreCase)) return child;
            Transform result = FindDeepChild(child, name);
            if (result != null) return result;
        }
        return null;
    }
    
    [Header("UI References")]
    public TMP_Dropdown micDropdown;
    public Image levelBarImage;

    [Header("Recording & Save Settings")]
    [Tooltip("The folder where recordings will be saved.")]
    [SerializeField] private string saveFolderPath = "";

    [Range(0.0001f, 0.5f)]
    public float threshold = 0.02f; 
    public float maxRecordTime = 60f;

    [Header("Silence Auto-Stop Settings")]
    [Tooltip("Seconds of silence before auto-stopping and saving.")]
    public float silenceDurationToStop = 2.0f;
    private float silenceTimer = 0f;

    [Header("Debug Info")]
    [SerializeField] private float currentMicLevel = 0f;
    [SerializeField] private bool isCurrentlyRecording = false;

    private string[] micDevices;
    private string currentMic;
    private AudioClip micClip;
    private bool isRecording = false;
    private int sampleRate = 44100;

    void StartAutoMic()
    {
        if (string.IsNullOrEmpty(saveFolderPath))
        {
            saveFolderPath = Application.persistentDataPath;
        }

        Microphone.GetDeviceCaps(null, out int minFreq, out int maxFreq);
        if (maxFreq >= 44100) sampleRate = 44100;
        else if (maxFreq >= 22050) sampleRate = 22050;
        else sampleRate = maxFreq > 0 ? maxFreq : 16000;

        InitializeMicrophones();
        
        if (!string.IsNullOrEmpty(currentMic))
        {
            micClip = Microphone.Start(currentMic, true, 1, sampleRate);
            isCurrentlyRecording = true;
        }
    }

    void InitializeMicrophones()
    {
        micDevices = Microphone.devices;
        if (micDevices.Length > 0)
        {
            if (micDropdown != null)
            {
                micDropdown.ClearOptions();
                List<string> options = new List<string>(micDevices);
                micDropdown.AddOptions(options);
                micDropdown.onValueChanged.AddListener(OnMicChanged);
                
                currentMic = micDevices[0];
                micDropdown.value = 0;
            }
            Debug.Log("Microphones detected: " + micDevices.Length);
        }
        else
        {
            Debug.LogError("No microphone found on your PC!");
        }
    }

    void OnMicChanged(int index)
    {
        if (index >= 0 && index < micDevices.Length)
        {
            if (isCurrentlyRecording)
            {
                Microphone.End(currentMic);
            }
            
            currentMic = micDevices[index];
            Debug.Log("Switched microphone to: " + currentMic);

            micClip = Microphone.Start(currentMic, true, 1, sampleRate);
            isCurrentlyRecording = true;
        }
    }

    void UpdateAutoMic()
    {
        if (micDevices == null || micDevices.Length == 0 || micClip == null) return;

        currentMicLevel = GetMicVolume();
        
        if (levelBarImage != null)
        {
            levelBarImage.fillAmount = Mathf.Clamp01(currentMicLevel * 15f);
        }

        if (!isRecording)
        {
            if (currentMicLevel > threshold)
            {
                StartActualRecording();
            }
        }
        else
        {
            if (currentMicLevel < threshold)
            {
                silenceTimer += Time.deltaTime;
                if (silenceTimer >= silenceDurationToStop)
                {
                    Debug.Log(">> Speech ended (Silence detected). Auto-stopping and saving...");
                    StopAndSaveRecording();
                }
            }
            else
            {
                silenceTimer = 0f;
            }

            if (!Microphone.IsRecording(currentMic))
            {
                StopAndSaveRecording();
            }
        }
    }

    float GetMicVolume()
    {
        int micPosition = Microphone.GetPosition(currentMic) - 128;
        if (micPosition < 0) return 0f;

        float[] waveData = new float[128];
        micClip.GetData(waveData, micPosition);
        
        float totalSum = 0;
        foreach (float sample in waveData)
        {
            totalSum += Mathf.Abs(sample);
        }
        return totalSum / 128f;
    }

    void StartActualRecording()
    {
        Microphone.End(currentMic);
        
        micClip = Microphone.Start(currentMic, false, (int)maxRecordTime, sampleRate);
        isRecording = true;
        silenceTimer = 0f;
        Debug.Log(">> Started recording because volume exceeded threshold! Level: " + currentMicLevel);
    }

    public void StopAndSaveRecording()
    {
        if (isRecording)
        {
            int recordedSamples = Microphone.GetPosition(currentMic);
            Microphone.End(currentMic);
            isRecording = false;

            
           //SaveAudioFile(recordedSamples);
           HandleWavData(micClip);
		

            micClip = Microphone.Start(currentMic, true, 1, sampleRate);
            isCurrentlyRecording = true;
        }
    }

    void SaveAudioFile(int recordedSamples)
    {
        if (!Directory.Exists(saveFolderPath))
        {
            Directory.CreateDirectory(saveFolderPath);
        }

        string fileName = "Audio_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string path = Path.Combine(saveFolderPath, fileName + ".wav");
        
        SaveWavToFile(path, micClip, recordedSamples);
        Debug.Log("WAV file successfully saved at: " + path);
    }

    bool SaveWavToFile(string filepath, AudioClip clip, int samples)
    {
        if (clip == null) return false;

        int hz = clip.frequency;
        int channels = clip.channels;
        int sampleCount = samples > 0 && samples < clip.samples * channels ? samples : clip.samples * channels;

        using (FileStream fileStream = CreateWavFile(filepath, channels, hz, sampleCount, out BinaryWriter writer))
        {
            if (fileStream == null) return false;

            float[] data = new float[sampleCount];
            clip.GetData(data, 0);

            foreach (var sample in data)
            {
                short val = (short)(Mathf.Clamp(sample, -1f, 1f) * 32767);
                writer.Write(val);
            }

            writer.Close();
            fileStream.Close();
        }
        return true;
    }

    FileStream CreateWavFile(string filepath, int channels, int hz, int sampleCount, out BinaryWriter writer)
    {
        try
        {
            var fileStream = new FileStream(filepath, FileMode.Create);
            writer = new BinaryWriter(fileStream);

            int subChunk2Size = sampleCount * 2;
            int chunkSize = 36 + subChunk2Size;
            int byteRate = hz * channels * 2;
            ushort blockAlign = (ushort)(channels * 2);

            string chunkID = "RIFF";
            writer.Write(chunkID.ToCharArray());
            writer.Write(chunkSize); 
            string format = "WAVE";
            writer.Write(format.ToCharArray());
            string subchunk1ID = "fmt ";
            writer.Write(subchunk1ID.ToCharArray());
            writer.Write(16); 
            writer.Write((ushort)1); 
            writer.Write((ushort)channels); 
            writer.Write(hz); 
            writer.Write(byteRate); 
            writer.Write(blockAlign); 
            writer.Write((ushort)16); 
            string subchunk2ID = "data";
            writer.Write(subchunk2ID.ToCharArray());
            writer.Write(subChunk2Size); 

            return fileStream;
        }
        catch (Exception ex)
        {
            Debug.LogError("Error creating WAV file: " + ex.Message);
            writer = null;
            return null;
        }
    }

    public void BrowseFolder()
    {
#if UNITY_EDITOR
        //string selectedPath = EditorUtility.OpenFolderPanel("Select Save Folder", "", "");
        //if (!string.IsNullOrEmpty(selectedPath))
        //{
        //    saveFolderPath = selectedPath;
        //    Debug.Log("New Save Folder: " + saveFolderPath);
        //}
#endif
    }

    private void OnDisableAutoMic()
    {
        if (micDevices != null && micDevices.Length > 0)
        {
            Microphone.End(currentMic);
        }
    }
}
