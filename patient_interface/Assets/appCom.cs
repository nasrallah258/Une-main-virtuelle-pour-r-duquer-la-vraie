using System.Collections;
using System.Collections.Generic;
using System.Text.Json;
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using System.Globalization;


public class NewBehaviourScript : MonoBehaviour
{
    // Conversation from name in unity to name in the rest of the project
	Dictionary<string, string> nameConversation = new Dictionary<string, string>
	{
	    { "pinky_tip_r", "Pinky_TIP"},
	    { "ring_tip_r", "Ring_TIP"},
	    { "middle_tip_r", "Middle_TIP"},
	    { "index_tip_r", "Index_TIP"},
	    { "thumb_tip_r", "Thumb_TIP"},

        { "pinky_tip_l", "Pinky_TIP"},
        { "ring_tip_l", "Ring_TIP"},
        { "middle_tip_l", "Middle_TIP"},
        { "index_tip_l", "Index_TIP"},
        { "thumb_tip_l", "Thumb_TIP"}
	};

    List<string> fingers = new List<string> {"Thumb", "Index", "Middle", "Ring", "Pinky"};


	double timeStartExercise; //time the current exercise started
	UdpClient client; //connection to the client
    GameObject rightHand; //3d model right hand
    GameObject leftHand; //3d model left hand
    GameObject activeHand; //3d model active hand
    GameObject instr; //text box for the instruction

    /*exercise "Hand Opening and Closing"*/
    GameObject growingSphere;
    MeshRenderer growingBallRenderer;

    /*exercise "Taping index"*/
    GameObject fallingSphere; //the ball that we push up everytime we perform the movement
    ballBehavior fallingBallBehavior;
    MeshRenderer fallingBallRenderer;
    GameObject referenceBar; //the reference bar in the background
    MeshRenderer referenceBarRenderer;
    double heightIndexStartExercise; //y position of the index when the exercise started
    bool reachedUpperThreshold = false;
    int score; //score for the user
    GameObject scoreDisplay;
    MeshRenderer scoreDisplayRenderer;


    /*Initializes all the variables with the right 3d objects*/
    void initialize(){
        timeStartExercise = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        client = new UdpClient();
        rightHand = GameObject.Find("Manus-Hand-Right");
        leftHand = GameObject.Find("Manus-Hand-Left");
        instr = GameObject.Find("instrText");
        scoreDisplay = GameObject.Find("scoreDisplay");
        scoreDisplayRenderer = scoreDisplay.GetComponent<MeshRenderer>();
        growingSphere = GameObject.Find("growingSphere");
        growingBallRenderer = growingSphere.GetComponent<MeshRenderer>();
        fallingSphere = GameObject.Find("fallingSphere");
        fallingBallBehavior = fallingSphere.GetComponent<ballBehavior>();
        fallingBallRenderer = fallingSphere.GetComponent<MeshRenderer>();
        referenceBar = GameObject.Find("referenceBar");
        referenceBarRenderer = referenceBar.GetComponent<MeshRenderer>();
    }

    /*Starts by initializing all the variables and using the left*/
    void Start()
    {
        initialize();
        rightHand.SetActive(false);
        activeHand = leftHand;
    }

    /*Returns the current y position of the index of the active hand*/
    double getIndexHeight(){
        Transform[] bones = activeHand.GetComponentsInChildren<Transform>();
        foreach (Transform bone in bones){
            if ((bone.name == "index_tip_r") || (bone.name == "index_tip_l")){
                return bone.position.y;
            }
        }
        return 0.0;
    }

    /*Triggers a "pushUp" of the ball if the move has been completed*/
    void updateBall(){
        if (getIndexHeight() - heightIndexStartExercise > -0.02){
            reachedUpperThreshold = true;
        }
        if ((getIndexHeight() - heightIndexStartExercise < -0.05) && reachedUpperThreshold){
            reachedUpperThreshold = false; 
            fallingBallBehavior.pushUp();
            ExerciseWorlds.Tap(); // un lotus éclot
        }
    }

    /*returns a JSON with all the information we need to send the Python server*/
    string createJsonStateHand(){
        Transform[] bones = activeHand.GetComponentsInChildren<Transform>();
        string jsonString = "{";
        jsonString += "\"Elapsed_Time_In_Milliseconds\" : "+(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-timeStartExercise).ToString(CultureInfo.CreateSpecificCulture("en-US"));
        foreach (Transform bone in bones)
        {
            if (nameConversation.ContainsKey(bone.name)){
                double angle;
                string prefix = nameConversation[bone.name];
                jsonString += ",";
                jsonString += "\""+prefix+"_Position_X" + "\" : "+(bone.position.x*100).ToString(CultureInfo.CreateSpecificCulture("en-US"));
                jsonString += ",\""+prefix+"_Position_Y" + "\" : "+(bone.position.y*100).ToString(CultureInfo.CreateSpecificCulture("en-US"));
                jsonString += ",\""+prefix+"_Position_Z" + "\" : "+(bone.position.z*100).ToString(CultureInfo.CreateSpecificCulture("en-US"));
                angle = bone.eulerAngles.z;
                if (activeHand == rightHand){
                    angle = 360-angle;
                }
                jsonString += ",\""+prefix+"_Rotation_X" + "\" : "+angle.ToString(CultureInfo.CreateSpecificCulture("en-US"));
            }
        }
        jsonString+="}";
        return jsonString;
    }

    /*Sends a certain string through the udp socket
    args
        string s : string to send*/
    void sendStringSocket(string s){ 
        byte[] data;
        data = Encoding.UTF8.GetBytes(s);
        client.Send(data, data.Length, "127.0.0.1", 10000);
    }

    /*Receives a message from the udp socket and updates the scene accordingly*/
    void handleMessage(){
        while(client.Available > 0){
            IPEndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);
            byte[] result = client.Receive(ref remoteEndPoint);
            string json = Encoding.UTF8.GetString(result);
            DataFrame dataFrame = JsonUtility.FromJson<DataFrame>(json);
            Debug.Log(dataFrame.type); //we print the types of message we receive in the console
            switch(dataFrame.type){
                case "instr": //display an instruction
                    instr.GetComponent<TMPro.TMP_Text>().text = dataFrame.instr;
                    break;

                case "activeHand": //change the hand that is measured
                    switch(dataFrame.activeHand){
                        case "right":
                            rightHand.SetActive(true);
                            leftHand.SetActive(false);
                            activeHand = rightHand;
                            break;

                        case "left":
                            rightHand.SetActive(false);
                            leftHand.SetActive(true);
                            activeHand = leftHand;
                            break;
                    }
                    break;

                /*"Sequential Finger Opposition" exercise*/
                case "shine": //make a certain finger start shining
                    ExerciseWorlds.Shine(dataFrame.shine);
                    for (int i = 0; i < 5; i++){
                        GameObject partSystem = GameObject.Find(fingers[i]+"shinyParts");
                        if ((dataFrame.shine == fingers[i]) || ("Thumb" == fingers[i])){
                            partSystem.GetComponent<ParticleSystem>().Play();
                        }
                        else{
                            partSystem.GetComponent<ParticleSystem>().Stop();
                        }
                    }
                    break;

                case "stopSFO": //stop all fingers shining
                    ExerciseWorlds.Finish(2);
                    for (int i = 0; i < 5; i++){
                        GameObject partSystem = GameObject.Find(fingers[i]+"shinyParts");
                        partSystem.GetComponent<ParticleSystem>().Stop();
                    }
                    break;

                /*"Hand Opening and Closing" exercise*/
                case "startHOC": //start displaying the growing sphere 
                    ExerciseWorlds.Show(1);
                    growingSphere.transform.localScale = new Vector3(0.01f, 0.01f, 0.01f);
                    growingBallRenderer.enabled = true;
                    break;

                case "stopHOC": //stop displaying the growing sphere 
                    ExerciseWorlds.Finish(1);
                    growingBallRenderer.enabled = false;
                    break;

                case "changeBallSize": //change size of the growing sphere 
                    ExerciseWorlds.SetCount(dataFrame.ballSize);
                    double ballSize = Math.Pow(1.2, dataFrame.ballSize)*0.05;
                    growingSphere.transform.localScale = new Vector3((float) ballSize, (float) ballSize, (float) ballSize);
                    break;


                /*"Finger Tapping Test" exercise*/
                case "startFTT": //start displaying the sphere, bar and score
                    ExerciseWorlds.Show(0);
                    fallingSphere.transform.position = new Vector3(-0.25f, -0.075f, 0f);
                    fallingBallRenderer.enabled = true;
                    referenceBarRenderer.enabled = true;
                    scoreDisplayRenderer.enabled = true;
                    heightIndexStartExercise = getIndexHeight();
                    score = 0;
                    scoreDisplay.GetComponent<TMPro.TMP_Text>().text = "Score : " + score;
                    break;

                case "stopFTT": //stop displaying the sphere, bar and score
                    ExerciseWorlds.Finish(0);
                    fallingBallRenderer.enabled = false;
                    referenceBarRenderer.enabled = false;
                    scoreDisplayRenderer.enabled = false;
                    break; 
            }
        }
    }

    /*Updates the score if the ball is in the right place*/
    void updateScoreFallingBall(){
        if ((fallingSphere.transform.position.y >= 0) && (fallingSphere.transform.position.y <= 0.16)){
            score += (int)(Time.deltaTime*1000);
            scoreDisplay.GetComponent<TMPro.TMP_Text>().text = "Score : " + score;
        }
    }

    /*Updates the entire scene*/
    void Update()
    {
        sendStringSocket(createJsonStateHand() + '\0'); //we use a null caracter to signify the end of a packet
        handleMessage();
        updateBall();
        updateScoreFallingBall();
    }

    void OnDisable()
    {
        client.Close();
    }
}

/*class with all the possible JSON fields we may receive*/
public class DataFrame
{
    public string type, instr, shine, activeHand;
    public int ballSize;
}