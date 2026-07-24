from math import isnan
from time import time

from data_processing import *

class Session:
    """Initiliazes all the variables"""
    def __init__(self):
        self.current_exercise = Exercise.Undef
        self.send_buffer_websocket = []
        self.send_buffer_unity = []
        self.last_processed = time()
        self.finger_index = -1
        self.exercise_data = None
        self.last_time_sent_live_data = 0

    """Handles the messages we can received from the webpage
    args
        message : dictionnary generated from the JSON received"""
    def handle_message_webpage(self, message):
        if message["type"] == "setExercise":
            self.start_exercise(message["exercise"])

        elif message["type"] == "activeHand":
            self.send_active_hand(message["activeHand"])

    """Starts an exercise and sends the appropriate messages to unity
    args
        exercise : string indicating which exercise"""
    def start_exercise(self, exercise):
        self.current_exercise = Exercise(exercise)
        self.finger_index = 1
        if exercise == "FTT":
            self.exercise_data = ExerciseData("FTT")
            self.send_instr(f"Tap your index 15 times")
            self.send_start_FTT()

        elif exercise == "SFO":
            self.exercise_data = ExerciseData("SFO")
            self.send_instr(f"Make your {fingers[self.finger_index].lower()} touch your thumb")
            self.send_shine(fingers[self.finger_index])

        elif exercise == "HOC":
            self.exercise_data = ExerciseData("HOC")
            self.send_start_HOC()
            self.send_instr(f"Open and close your first 10 times")
            self.calibration_angle_HOC = None

        elif exercise == "Undef": #this is to stop all the exercices
            self.send_stop_FTT()
            self.send_stop_SFO()
            self.send_stop_HOC();
            self.send_instr(f"")

    """Sends a message to the web page using the websocket
    args
        payload : a dictionary that will be turned into a JSON
    """
    def send_websocket(self, payload):
        self.send_buffer_websocket.append(json.dumps(payload))


    """Adds to the send buffer to Unity"""
    def send_unity(self, payload):
        self.send_buffer_unity.append(json.dumps(payload))

    """Sends which hand we use to Unity
    hand : either "left" or "right" """ 
    def send_active_hand(self, hand):
        self.send_unity({"type" : "activeHand", "activeHand" : hand})

    """Sends the instruction to be followed to both Unity and the web page
    args
        instr : the instruction as a string 
    """
    def send_instr(self, instr):
        payload = {"type" : "instr", "instr" : instr}
        self.send_websocket(payload)
        self.send_unity(payload)

    """Sends which finger we want to make shine. This is used to indicate the finger that has to touch the thumb in the SFO exercise
    args
        finger : "Thumb", "Index", "Middle", or "Ring"
    """
    def send_shine(self, finger):
        self.send_unity({"type" : "shine", "shine": finger})

    """Sends to stop all the fingers shining
    """
    def send_stop_SFO(self):
        self.send_unity({"type" : "stopSFO"})

    """Send to display the ball the grows everytime you close your hand for the HOC exercise
    """
    def send_start_HOC(self):
        self.send_unity({"type" : "startHOC"})

    """Send to stop displaying the ball the grows everytime you close your hand for the HOC exercise
    """
    def send_stop_HOC(self):
        self.send_unity({"type" : "stopHOC"})

    """Sends the current ball size for the HOC exercise
    args
        size : positive integer
    """
    def send_ball_size(self, size):
        self.last_sent_ball_size = time()
        self.send_unity({"type" : "changeBallSize", "ballSize" : size})

    """Sends to start displaying the visual elements of the FTT exercise
    """
    def send_start_FTT(self):
        self.send_unity({"type" : "startFTT"})

    """Sends to stop displaying the visual elements of the FTT exercise
    """
    def send_stop_FTT(self):
        self.send_unity({"type" : "stopFTT"})


    """Sends live data to the web page
    args
        live_data : a dictionary that associates a float to each finger except the thumb """
    def send_live_data(self, live_data):
        if time() - self.last_time_sent_live_data < 0.03:
            return

        self.last_time_sent_live_data = time()
        payload = {"type": "live_data", "to_plot" : live_data}
        self.send_websocket(payload)

    """Sends data for one finger during an SFO exercise
    args
        SFO_data : a dictionary with the smoothness and duration of the movement"""
    def send_SFO_data(self, SFO_data):
        SFO_data["type"] = "SFO"
        self.send_websocket(SFO_data)

    """
    Sends data for the FTT exercise
    args
        times : a list with the duration of each repetition
        independence : a dictionary with the independence of the middle, ring and pinky fingers

    """
    def send_FTT_data(self, times, independence):
        payload = {"type": "FTT", "times" : times, "independence" : independence}
        self.send_websocket(payload)

    """
    Sends data for the HOC exercise
    args
        times : a list with the duration of each repetition
        rom : a dictionary with the range of motion for every finger except the thumb
    """
    def send_HOC_data(self, times, rom):
        payload = {"type": "HOC", "times" : times, "rom": rom}
        self.send_websocket(payload)


    """When we receive new live data from Unity we update the web page, calculate if the exercise is over and update the state accordingly 
    new_data : data frame from unity
    """
    def update_FTT(self, new_data):
        d = {}
        for finger_index in range(1, 5):
            d[fingers[finger_index]] = new_data[f"{fingers[finger_index]}_TIP_Position_Y"]

        self.send_live_data(d)
        if (data:=self.exercise_data.new_data()):
            duration, independence = data
            self.send_stop_FTT()
            self.send_FTT_data(duration, independence)
            self.current_exercise = Exercise.Undef
            self.send_instr(f"Exercise over")

    """When we receive new live data from Unity we update the web page, calculate if the exercise is over and update the state accordingly
    new_data : data frame from unity
    """
    def update_SFO(self, new_data):
        d = {}
        for finger_index in range(1, 5):
            d[fingers[finger_index]] = ExerciseData.distance_thumb_finger(new_data, fingers[finger_index])

        self.send_live_data(d)
        current_finger = fingers[self.finger_index]
        if (data:=self.exercise_data.new_data()):
            self.send_SFO_data(data)
            self.finger_index += 1
            if self.finger_index == 5:
                self.current_exercise = Exercise.Undef
                self.send_stop_SFO()
                self.send_instr(f"Exercise over")

            else:
                self.send_instr(f"Make your {fingers[self.finger_index].lower()} touch your thumb")
                self.send_shine(fingers[self.finger_index])

    """This updates self.calibration_angle_HOC at the beginning of the HOC exercise so that we don't have values looping around from 360° to 0°
    args
        new_data : the first data frame received after starting the HOC exercise"""
    def calibrate_angle_HOC(self, new_data):
        angles = []
        for finger_index in range(1, 5):
            angles.append(new_data[f"{fingers[finger_index]}_TIP_Rotation_X"])

        if max(angles)-min(angles) > 100:
            min_angle = 0

        else:
            min_angle = sum(angles)/4

        return (min_angle + 100) % 360

    """When we receive new live data from Unity we update the web page, calculate if the exercise is over and update the state accordingly
    new_data : data frame from unity
    """
    def update_HOC(self, new_data):
        d = {}
        for finger_index in range(1, 5):
            d[fingers[finger_index]] = self.exercise_data.convert_angle(new_data[f"{fingers[finger_index]}_TIP_Rotation_X"])

        self.send_live_data(d)
        data = self.exercise_data.new_data()
        if not data:
            return

        time_bumps, rom = data
        self.send_ball_size(len(time_bumps))
        if len(time_bumps) >= 10:
            self.send_stop_HOC()
            duration = []
            for i in range(9):
                duration.append((time_bumps[i+1]-time_bumps[i])/1000)
                
            self.send_HOC_data(duration, rom)
            self.data = []
            self.current_exercise = Exercise.Undef
            self.send_instr(f"Exercise over")

    """When we receive new live data from Unity we update the web page, calculate if the exercise is over and update the state accordingly
    new_data : data frame from unity
    """
    def update(self, new_data):
        if self.current_exercise == Exercise.Undef:
            return 

        if self.current_exercise == Exercise.HOC and isnan(self.exercise_data.calibration_angle_HOC):
            self.exercise_data.calibration_angle_HOC = self.calibrate_angle_HOC(new_data)

        self.exercise_data.update(new_data)
        if self.current_exercise == Exercise.FTT:
            self.update_FTT(new_data)

        if self.current_exercise == Exercise.SFO:
            self.update_SFO(new_data)

        if self.current_exercise == Exercise.HOC:
            self.update_HOC(new_data)

    def process_data(self):
        if self.exercise_data and self.exercise_data.data:
            self.exercise_data.process_data()

    """
    Checks whether there is still data to be sent to the web page. If so, it returns it. Otherwise it returns None
    """
    def to_send_websocket(self):
        if self.send_buffer_websocket:
            first_msg = self.send_buffer_websocket[0]
            del self.send_buffer_websocket[0]
            return first_msg

        else:
            return None

    """
    Checks whether there is still data to be sent to unity. If so, it returns it. Otherwise it returns None
    """
    def to_send_unity(self):
        if self.send_buffer_unity:
            first_msg = self.send_buffer_unity[0]
            del self.send_buffer_unity[0]
            return first_msg

        else:
            return None
