/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2026
 *	
 *	"RememberStateMachine.cs"
 * 
 *	This script is attached to StateMachine components whose State we wish to save.
 * 
 */

using UnityEngine;

namespace AC
{

	/**
	 * Attach this to StateMachine components whose state you wish to save.
	 */
	[AddComponentMenu("Adventure Creator/Save system/Remember StateMachine")]
	[HelpURL("https://www.adventurecreator.org/scripting-guide/class_a_c_1_1_remember_state_machine.html")]
	public class RememberStateMachine : Remember
	{

		public override string SaveData ()
		{
			StateMachineData data = new StateMachineData();
			data.objectID = constantID;
			data.savePrevented = savePrevented;

			StateMachine stateMachine = GetComponent <StateMachine>();
			if (stateMachine && stateMachine.CurrentState != null)
			{
				data.currentStateID = stateMachine.CurrentState.ID;
			}
			else
			{
				data.currentStateID = -1;
			}

			return Serializer.SaveScriptData <StateMachineData> (data);
		}
		

		public override void LoadData (string stringData)
		{
			StateMachineData data = Serializer.LoadScriptData <StateMachineData> (stringData);
			if (data == null) return;
			SavePrevented = data.savePrevented; if (savePrevented) return;

			StateMachine stateMachine = GetComponent <StateMachine>();
			if (stateMachine)
			{
				stateMachine.ChangeState(data.currentStateID, true, true);
			}
		}
	
	}


	/** A data container used by the RememberStateMachine script. */
	[System.Serializable]
	public class StateMachineData : RememberData
	{

		/** The ID number of the current state */
		public int currentStateID;

		/** The default Constructor. */
		public StateMachineData () { }

	}

}
