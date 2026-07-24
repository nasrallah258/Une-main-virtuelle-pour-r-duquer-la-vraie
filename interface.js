/*Handles the messages we receive from the Python Server
args
    data : dictionary derived from the JSON
*/
function message_handler(data){
    let instr_el = document.getElementById("instr");
    console.log(data["type"]);
    switch(data["type"]){
        case "instr":
            instr_el.textContent = data["instr"]; //display the instruction
            break;

        case "live_data": //updates the graph of live data
            for (const [chart_name, value] of Object.entries(data["to_plot"])) {
                if (charts.hasOwnProperty(chart_name)){
                    const now = Date.now();
                    let label = Math.round((now -beginning_exercise_time)/100)/10
                    add_data_to_chart(label, value, charts[chart_name], 250)
                }
            }
            break;

        case "FTT": //displays the final data for the "Finger Tapping Test" exercise
            data_to_save["FTT"] = data;
            let times_FTT = data["times"];

            for (let i = 0; i < times_FTT.length; i++){
                add_data_to_chart(i, times_FTT[i], graph_FTT, 14)
            }
            let independence = data["independence"]
            let pinky_ind = document.getElementById("Pinky_IND");
            let ring_ind = document.getElementById("Ring_IND");
            let middle_ind = document.getElementById("Middle_IND");
            middle_ind.textContent = independence["Middle"];
            ring_ind.textContent = independence["Ring"];
            pinky_ind.textContent = independence["Pinky"];
            break;

        case "SFO": //displays the final data for the "Sequential Finger Opposition" exercise
            data_to_save["SFO"][data["finger"]] = data;
            let finger = data["finger"];
            let finger_nsm = document.getElementById(finger+"_NSM");
            let finger_ldsj = document.getElementById(finger+"_LDSJ");
            let finger_sparc = document.getElementById(finger+"_SPARC");
            let finger_time = document.getElementById(finger+"_Time");
            finger_nsm.textContent = data["NSM"];
            finger_ldsj.textContent = data["LDSJ"];
            finger_sparc.textContent = data["SPARC"];
            finger_time.textContent = data["Time"];
            break

        case "HOC": //displays the final data for the "Hand Opening and Closing" exercise
            data_to_save["HOC"] = data;
            let times_HOC = data["times"];
            for (let i = 0; i < times_HOC.length; i++){
                add_data_to_chart(i, times_HOC[i], graph_HOC, 9)
            }
            let rom = data["rom"]
            let pinky_range = document.getElementById("Pinky_Range");
            let ring_range = document.getElementById("Ring_Range");
            let middle_range = document.getElementById("Middle_Range");
            let index_range = document.getElementById("Index_Range");
            index_range.textContent = rom["Index"];
            middle_range.textContent = rom["Middle"];
            ring_range.textContent = rom["Ring"];
            pinky_range.textContent = rom["Pinky"];
            break;
    }
}


/*Sends the python server the exercise to start
args
    exercise : the exercise to start
*/
function send_exercise(exercise){
    let payload = {"type" : "setExercise", "exercise" : exercise};
    if (socket.readyState === WebSocket.OPEN){
        socket.send(JSON.stringify(payload));
    }
}

/*Sends the python server the hand to use
args
    hand : the hand to use
*/
function send_active_hand(hand){
    let payload = {"type" : "activeHand", "activeHand" : hand};
    if (socket.readyState === WebSocket.OPEN) {
        socket.send(JSON.stringify(payload));
    }
}

/*Starts the task that is currently selected*/
function start_task() {
    beginning_exercise_time = Date.now();
    const task = document.getElementById("taskSelect").value;
    send_exercise(task);    
}

/*Switches to the hand that is currently selected*/
function change_hand(){
    const hand = document.getElementById("handSelect").value;
    send_active_hand(hand);
}

/*Changes the task displayed based on the drop-down menu*/
function change_displayed_task(){
    const statistics_FTT = document.getElementById("statistics_FTT"); 
    const statistics_SFO = document.getElementById("statistics_SFO"); 
    const statistics_HOC = document.getElementById("statistics_HOC"); 
    const all_statistics = {"FTT" : statistics_FTT, "SFO" : statistics_SFO, "HOC" : statistics_HOC};

    send_exercise("Undef"); //if an exercise was ongoing we stop it 

    let selectedTask = document.getElementById("taskSelect").value;
    let data_el = document.getElementById('live_data');
    for (const [task, statistics_box] of Object.entries(all_statistics)) { //we hide all the non-relevant html
        if (task == selectedTask){
            statistics_box.style.display = "flex";
        }
        else{
            statistics_box.style.display = "none";
        }
    }
    data_el.innerHTML = ""; //we reset the live data indicators on the right
    charts = {}
    switch(selectedTask){
        case "FTT":
            for (let i = 0; i < 4; i++){
                charts[fingers[i]] = add_chart(data_el, `Height ${fingers[i]}`, -15, 15, 50);
            }
            break;

        case "SFO":
            for (let i = 0; i < 4; i++){
                charts[fingers[i]] = add_chart(data_el, `Distance ${fingers[i]} Thumb`, 0, 20, 50);
            }
            break;

        case "HOC":
            for (let i = 0; i < 4; i++){
                charts[fingers[i]] = add_chart(data_el, `Angle ${fingers[i]}`, 0, 360, 50);
            }
            break;
    }
}

/*Returns a filename for the data we download based on the current date and hand being measured*/
function get_filename() {
  const now = new Date();
  const hand = document.getElementById("handSelect").value;
  return [
    String(now.getMinutes()).padStart(2, "0"),
    String(now.getHours()).padStart(2, "0"),
    String(now.getDate()).padStart(2, "0"),
    String(now.getMonth() + 1).padStart(2, "0"),
    now.getFullYear(),
    hand
  ].join("_");
}

/*Downloads a file with the information for each exercise*/
function download_data() {
  const content = JSON.stringify(data_to_save);
  const blob = new Blob([content], {
    type: "application/json"
  });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = get_filename()+".json";
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  URL.revokeObjectURL(url);
}

/*Load a file with the information for each exercise*/
async function load_data(event){
    const file = event.target.files[0];
    console.log(await file.text());
    let content = JSON.parse(await file.text());
    for (const [field, metricValues] of Object.entries(content)) {
        if (metricValues){
            if (field == "FTT" || field == "HOC"){
                message_handler(metricValues);
            }
            else if (field == "SFO"){
                for (let i = 0; i < 4; i++){
                    if (metricValues[fingers[i]]){
                        message_handler(metricValues[fingers[i]]);
                    }
                }
            }
        }
    }
}

/*Adds a chart to a certain html div
args
    holder : the html div object
    chart_name : the name of the chart
    min_v : the minimum value on the chart
    max_v : the maximum vlaue on the chart
    width : the width of the chart
*/
function add_chart(holder, chart_name, min_v, max_v, width){
    let canvas_container = document.createElement("div");
    let canvas = document.createElement("canvas");
    canvas_container.style.width = width+"%";
    canvas_container.className  = "canvas_container"
    canvas_container.appendChild(canvas);
    holder.appendChild(canvas_container);
    return new Chart(canvas, {
        type: 'line',
        data: {
            labels: [],
            datasets: [{
                label: chart_name,
                data: [],
                borderColor: 'rgb(75, 192, 192)',
                tension: 0.3
            }]
        },
        options: {
            responsive: true,
            animation: false,
            scales: {
                y: {
                    min: min_v,
                    max : max_v
                }
            }
        }
    });
}

/*Adds a new data point to a chart
args
    time : the time of the data point (x axis)
    value : the value of the data piont (y axis)
    chart : the chart object
*/
function add_data_to_chart(time, value, chart, max_nb_el){
    chart.data.labels.push(time);
    chart.data.datasets[0].data.push(value);
    if (chart.data.labels.length > max_nb_el) {
        chart.data.labels.shift();
        chart.data.datasets[0].data.shift();
    }
    chart.update();
}


const socket = new WebSocket("ws://localhost:8765"); //websocket to the Python Server
socket.addEventListener("message", (event) => message_handler(JSON.parse(event.data)));

const fingers = ["Index", "Middle", "Ring", "Pinky"];
let charts = {};

let beginning_exercise_time;

// FFT : Fast Finger Tapping, SFO : Sequential Finger Opposition, HOC : Hand Opening and Closing
let data_to_save = {"FTT" : null, "SFO" : {"Index" : null, "Middle" : null, "Ring" : null, "Pinky" : null}, "HOC" : null} //The information that needs to be saved

let statistics_holder_FFT = document.getElementById("statistics_FTT");
let statistics_holder_HOC = document.getElementById("statistics_HOC");

let graph_FTT = add_chart(statistics_holder_FFT, "Time for each tap", 0, 5, 80);
let graph_HOC = add_chart(statistics_holder_HOC, "Time for each move", 0, 6, 80);

change_displayed_task();

document.getElementById("handSelect").value = "left"; //the default hand id left
change_hand();

document.getElementById("metricLoader").addEventListener("change", load_data);