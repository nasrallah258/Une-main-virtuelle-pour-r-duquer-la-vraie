using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ballBehavior : MonoBehaviour
{
    // Start is called before the first frame update

    public bool push = false;
    void Start()
    {
        
    }

    /*function that pushes the ball up*/
    public void pushUp(){
    	Rigidbody rb = GetComponent<Rigidbody>();
    	rb.WakeUp();
    	rb.AddForce(Vector3.up * 0.07f, ForceMode.Impulse);
    }

    // If another script wants to push the ball up, it sets the global variable push to True
    void Update()
    {
        if (push){
        	push = false;
        	pushUp();
        }
    }
}
