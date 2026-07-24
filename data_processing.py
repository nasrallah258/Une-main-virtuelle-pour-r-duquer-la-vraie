import numpy as np
from scipy.signal import savgol_filter
from scipy.fft import rfft, rfftfreq
import json
from enum import Enum, auto
from time import time

class Exercise(Enum):
    Undef = "Undef"
    FTT = "FTT"
    SFO = "SFO"
    HOC = "HOC"

fingers = ["Thumb", "Index", "Middle", "Ring", "Pinky"]


class ExerciseData:
    """Initiliazes all the variables"""
    def __init__(self, exercise):
        self.data = []
        self.current_exercise = Exercise(exercise)
        self.data_buffer = None
        self.finger_index = 1
        self.calibration_angle_HOC = float("NaN")

    """This returns data for the websocket_server (for example fluidity metrics after an exercise is complete)"""
    def new_data(self):
        if self.data_buffer == None:
            return None

        res = self.data_buffer
        self.data_buffer = None
        return res


    """This adds to the buffer when new data is received from Unity
    args
        new_data : the new data from unity"""
    def update(self, new_data):
        self.data.append(new_data)

    """This processes the data in the buffer and if appropriate adds results to the data_buffer (to be returned by the method new_data)
    """
    def process_data(self):
        if self.current_exercise == Exercise.FTT:
            self.process_FTT()

        if self.current_exercise == Exercise.SFO:
            self.process_SFO()

        if self.current_exercise == Exercise.HOC:
            self.process_HOC()

    """This processes the data in the buffer for the Finger Tapping Test exercise and if appropriate adds results to the data_buffer (to be returned by the method new_data) 
    """
    def process_FTT(self):
        pos = np.array([data_frame["Index_TIP_Position_Y"] for data_frame in self.data])
        time_data = np.array([data_frame["Elapsed_Time_In_Milliseconds"] for data_frame in self.data])
        time_bumps = self.number_bumps(3, pos, time_data)
        if len(time_bumps) >= 15: #if the movement has been repeated at least 15 times
            independence = self.independence(self.data)
            duration = []
            for i in range(14):
                duration.append((time_bumps[i+1]-time_bumps[i])/1000)

            for k, v in independence.items():
                independence[k] = round(v*10, 1)

            self.data_buffer = duration, independence

    """This processes the data in the buffer for the Sequential Finger Opposition exercise and if appropriate adds results to the data_buffer (to be returned by the method new_data) 
    """
    def process_SFO(self):
        threshold_by_finger = {
        "Index" : 2.5, 
        "Middle" : 3,
        "Ring" : 3,
        "Pinky" : 4
        }
        if self.finger_index >= 5:
            return 

        current_finger = fingers[self.finger_index]
        if ExerciseData.distance_thumb_finger(self.data[-1], current_finger) <= threshold_by_finger[current_finger]:
            self.data_buffer = self.analyse_SFO()
            self.data = []
            if self.data_buffer:
                self.finger_index += 1

    """This processes the data in the buffer for the Hand Opening and Closing exercise and if appropriate adds results to the data_buffer (to be returned by the method new_data) 
    """
    def process_HOC(self):
        angle_index = np.array([self.convert_angle(data_frame["Index_TIP_Rotation_X"]) for data_frame in self.data])
        angle_middle = np.array([self.convert_angle(data_frame["Middle_TIP_Rotation_X"]) for data_frame in self.data])
        angle_ring = np.array([self.convert_angle(data_frame["Ring_TIP_Rotation_X"]) for data_frame in self.data])
        angle_pinky = np.array([self.convert_angle(data_frame["Pinky_TIP_Rotation_X"]) for data_frame in self.data])
        time_data = np.array([data_frame["Elapsed_Time_In_Milliseconds"] for data_frame in self.data])
        time_bumps = self.number_bumps(100, (angle_index+angle_middle+angle_ring+angle_pinky)/4, time_data)
        rom = {
            "Index" : round(angle_index.max() - angle_index.min()),
            "Middle" : round(angle_middle.max() - angle_middle.min()),
            "Ring" : round(angle_ring.max() - angle_ring.min()),
            "Pinky" : round(angle_pinky.max() - angle_pinky.min()),
        }
        self.data_buffer = time_bumps, rom

    """
    Converts the angle based on the calibration done at the begnining of the HOC exercise
    args
        angle : the angle to be converted
    """
    def convert_angle(self, angle):
        return (angle-self.calibration_angle_HOC)%360

    """
    Calculates the independence coefficient based on the buffered_data
    """
    @staticmethod
    def independence(data):
        time = np.array([data_frame["Elapsed_Time_In_Milliseconds"] for data_frame in data])
        pos_index = np.array([data_frame["Index_TIP_Position_Y"] for data_frame in data])
        velocity_index = np.gradient(pos_index, time)
        independence = {}
        for finger in fingers[2:]:
            pos_finger = np.array([data_frame[f"{finger}_TIP_Position_Y"] for data_frame in data])
            velocity_finger = np.gradient(pos_finger, time)
            ratio = velocity_finger.std() / velocity_index.std()
            independence[finger] = np.corrcoef(velocity_index, velocity_finger)[0, 1]*ratio

        return independence

    """
    For a movements consisting of going up and down, calculates the times for the end of each repetition of the movement
    args
        range_bump : the range the movement must go to be counted as a repetition
        pos : array of positions 
        time : time the time for each position 
    """
    @staticmethod
    def number_bumps(range_bump, pos, time):
        if pos.max() - pos.min() < range_bump:
            return []

        middle = (pos.max() + pos.min())/2
        upper_bound, lower_bound = middle+range_bump/6, middle-range_bump/6
        times = []
        reached_low = False
        for t, y in zip(time, pos):
            if y < lower_bound and not reached_low:
                reached_low = True
                times.append(t)

            if y > upper_bound:
                reached_low = False

        return times

    """Does the analysis of the smoothness metrics based on the buffered data. If the analysis is successful, it returns it"""
    def analyse_SFO(self):
        dist_max = 0
        starting_point = 0
        for i, data in enumerate(self.data):
            dist = ExerciseData.distance_thumb_finger(data, fingers[self.finger_index])
            finger = fingers[self.finger_index]
            if dist > dist_max:
                dist_max = dist

            if dist > 0.8*dist_max: #we detect when the actual movement starts
                starting_point = i 

        if len(self.data[starting_point:]) <= 10:
            return False

        finger = fingers[self.finger_index]
        data = self.data[starting_point:]

        times = [data_frame["Elapsed_Time_In_Milliseconds"]/1000 for data_frame in data]
        position_x = np.array([data_frame[f"{finger}_TIP_Position_X"] for data_frame in data])
        position_y = np.array([data_frame[f"{finger}_TIP_Position_Y"] for data_frame in data])
        position_z = np.array([data_frame[f"{finger}_TIP_Position_Z"] for data_frame in data])

        position_x = savgol_filter(position_x, window_length=10, polyorder=2) #we get rid of the noise
        position_y = savgol_filter(position_y, window_length=10, polyorder=2)
        position_z = savgol_filter(position_z, window_length=10, polyorder=2)

        speed_x = self.getnthderivative(position_x, times, 1)
        speed_y = self.getnthderivative(position_y, times, 1)
        speed_z = self.getnthderivative(position_z, times, 1)

        nsm_smooth = self.number_sub_movements(times, speed_x, speed_y, speed_z)
        ldsj_smooth = self.log_dimensionless_squared_jerk(times, speed_x, speed_y, speed_z)
        sparc_smoomth = self.SPARC_smoothness(times, speed_x, speed_y, speed_z)
        time = (data[-1]["Elapsed_Time_In_Milliseconds"]-data[0]["Elapsed_Time_In_Milliseconds"])/1000

        SFO_data = {
        "finger" : fingers[self.finger_index],
        "NSM" : nsm_smooth,
        "LDSJ" : round(ldsj_smooth, 2),
        "SPARC" : round(sparc_smoomth, 2),
        "Time" : round(time, 2)
        }
        return SFO_data

    """
    Calcules the number of sub movements (how many times we slow down and speed up again) after smoothing the data a bit
    args
        data : buffered data
        finger : "Index", "Middle", "Ring" or "Pinky"
    """
    @classmethod
    def number_sub_movements(cls, times, speed_x, speed_y, speed_z):
        speed = np.sqrt(speed_x**2 + speed_y**2 + speed_z**2)
        cnt = 0
        for i in range(len(speed) - 2):
            if speed[i] <= speed[i+1] and speed[i+1] > speed[i+2]:
                cnt += 1

        return cnt

    """
    Calcules LDSJ fluidity metric
    args
        data : buffered data
        finger : "Index", "Middle", "Ring" or "Pinky"
    """
    @classmethod
    def log_dimensionless_squared_jerk(cls, times, speed_x, speed_y, speed_z):
        speed = np.sqrt(speed_x**2 + speed_y**2 + speed_z**2)

        jerk_x = cls.getnthderivative(speed_x, times, 2)
        jerk_y = cls.getnthderivative(speed_y, times, 2)
        jerk_z = cls.getnthderivative(speed_z, times, 2)

        jerk_squared = jerk_x**2 + jerk_y**2 + jerk_z**2

        return np.log(np.trapezoid(jerk_squared, times)*(times[-1]-times[0])**3/speed.max()**2)


    """
    Calcules SPARC fluidity metric
    args
        data : buffered data
        finger : "Index", "Middle", "Ring" or "Pinky"
    """
    @classmethod
    def SPARC_smoothness(cls, times, speed_x, speed_y, speed_z):
        speed = np.sqrt(speed_x**2 + speed_y**2 + speed_z**2)
        fourrier_signal = np.abs(np.fft.rfft(speed))
        fourrier_signal = fourrier_signal / fourrier_signal[0]

        limit = 0
        for i, f in enumerate(fourrier_signal):
            if f >= fourrier_signal.mean()/2:
                limit = i

        fourrier_signal_derivative = np.diff(fourrier_signal)

        if limit == 0:
            return float("nan")

        return np.trapezoid(np.sqrt(fourrier_signal_derivative**2+(1/limit)**2))

    """
    Calculates the distance between the thumb and a finger
    args
        finger : "Index", "Middle", "Ring" or "Pinky"
    """
    @staticmethod
    def distance_thumb_finger(data, finger):
        thumb_pos = np.array([data["Thumb_TIP_Position_X"], data["Thumb_TIP_Position_Y"], data["Thumb_TIP_Position_Z"]])
        finger_pos = np.array([data[f"{finger}_TIP_Position_X"], data[f"{finger}_TIP_Position_Y"], data[f"{finger}_TIP_Position_Z"]])
        return np.linalg.norm(thumb_pos - finger_pos)

    """
    Calculates the nth deriative of a certain function
    args
        values : the values of the function
        times : the times these values were taken
        n : nth derivative 
    """
    @staticmethod
    def getnthderivative(values, times, n):
        for _ in range(n):
            values = np.gradient(values, times)

        return values