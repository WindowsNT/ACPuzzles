/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2026
 *	
 *	"ActionStateSet.cs"
 * 
 *	Sets a StateMachine's State
 * 
 */

using UnityEngine;
using System.Collections.Generic;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace AC
{
	
	[System.Serializable]
	public class ActionStateSet : Action
	{
		
		public int constantID = 0;
		public int parameterID = -1;
		public StateMachine stateMachine;
		protected StateMachine runtimeStateMachine;
		
		public enum ChooseStateBy { ID=0, Name=1 };
		public ChooseStateBy chooseStateBy = ChooseStateBy.ID;
		
		public int stateID;
		public string stateName;
		public int stateIDParameterID = -1;
		
		public bool canReEnterCurrent;
		public bool isInstant;


		public override ActionCategory Category { get { return ActionCategory.StateMachine; }}
		public override string Title { get { return "Set state"; }}
		public override string Description { get { return "Sets a State Machine's state."; }}
		
		
		public override void AssignValues (List<ActionParameter> parameters)
		{
			runtimeStateMachine = AssignFile(parameters, parameterID, constantID, stateMachine);
			
			switch(chooseStateBy)
			{
				case ChooseStateBy.ID:
					stateID = AssignInteger(parameters, stateIDParameterID, stateID);
					break;
					
				default:
					stateName = AssignString(parameters, stateIDParameterID, stateName);
					break;
			}
		}
		
		
		public override float Run ()
		{
			if (runtimeStateMachine == null) return 0f;

			switch(chooseStateBy)
			{
				case ChooseStateBy.ID:
					runtimeStateMachine.ChangeState(stateID, canReEnterCurrent, isInstant);
					break;
					
				default:
					runtimeStateMachine.ChangeState(stateName, canReEnterCurrent, isInstant);
					break;
			}
			return 0f;
		}

		
		#if UNITY_EDITOR
		
		public override void ShowGUI (List<ActionParameter> parameters)
		{
			ComponentField ("State machine:", ref stateMachine, ref constantID, parameters, ref parameterID);

			if (stateMachine)
			{
				chooseStateBy = ChooseStateBy.ID;
				int stateIndex = -1;
				for(int i = 0; i < stateMachine.States.Count; i++)
				{
					if (stateMachine.States[i].ID == stateID)
					{
						stateIndex = i;
					}
				}
				
				if (stateMachine.States.Count == 0)
				{
					EditorGUILayout.HelpBox("No States defined!", MessageType.Warning);
				}
				else
				{
					PopupField ("State:", ref stateIndex, stateMachine.StateLabels, parameters, ref stateIDParameterID, "State ID:");
				}
				
				if (stateIndex >= 0 && stateIndex < stateMachine.States.Count)
				{
					stateID = stateMachine.States[stateIndex].ID;
				}
			}
			else
			{
				chooseStateBy = (ChooseStateBy) EditorGUILayout.EnumPopup ("Choose state by:", chooseStateBy);
				switch(chooseStateBy)
				{
					case ChooseStateBy.ID:
						IntField("State ID:", ref stateID, parameters, ref stateIDParameterID);
						break;
						
					default:
						TextField("State name:", ref stateName, parameters, ref stateIDParameterID);
						break;
				}
			}
			
			canReEnterCurrent = EditorGUILayout.Toggle ("Restart if current?", canReEnterCurrent);
			isInstant = EditorGUILayout.Toggle ("Set instantly?", isInstant);
		}


		public override void AssignConstantIDs (bool saveScriptsToo, bool fromAssetFile)
		{
			if (saveScriptsToo)
			{
				AddSaveScript <RememberStateMachine> (stateMachine);
			}
			constantID = AssignConstantID<StateMachine> (stateMachine, constantID, parameterID);
		}

		
		public override string SetLabel ()
		{
			if (stateMachine != null && stateIDParameterID < 0)
			{
				return stateMachine.gameObject.name + " " + stateID;
			}
			if (chooseStateBy == ChooseStateBy.Name && stateIDParameterID > 0)
			{
				return stateName;
			}
			return string.Empty;
		}


		public override bool ReferencesObjectOrID (GameObject gameObject, int id)
		{
			if (parameterID < 0)
			{
				if (stateMachine && stateMachine.gameObject == gameObject) return true;
				if (constantID == id && id != 0) return true;
			}
			return base.ReferencesObjectOrID (gameObject, id);
		}
		
		#endif


		/**
		 * <summary>Creates a new instance of the 'StateMachine: Set state' Action</summary>
		 * <param name = "stateMachine">The StateMachine component to affect</param>
		 * <param name = "stateID">The ID of the new state to set</param>
		 * <param name = "canReEnterCurrent">If True, and the StateMachine is already in the chosen state, the state will be restarted</param>
		 * <param name = "isInstant">If True, then the current's state Exit logic will be bypassed</param>
		 * <returns>The generated Action</returns>
		 */
		public static ActionStateSet CreateNew (StateMachine stateMachine, int stateID, bool canReEnterCurrent = false, bool isInstant = false)
		{
			ActionStateSet newAction = CreateNew<ActionStateSet> ();
			newAction.stateMachine = stateMachine;
			newAction.TryAssignConstantID (newAction.stateMachine, ref newAction.constantID);
			newAction.chooseStateBy = ChooseStateBy.ID;
			newAction.stateID = stateID;
			newAction.canReEnterCurrent = canReEnterCurrent;
			newAction.isInstant = isInstant;
			return newAction;
		}
		
		
		/**
		 * <summary>Creates a new instance of the 'StateMachine: Set state' Action</summary>
		 * <param name = "stateMachine">The StateMachine component to affect</param>
		 * <param name = "stateName">The name of the new state to set</param>
		 * <param name = "canReEnterCurrent">If True, and the StateMachine is already in the chosen state, the state will be restarted</param>
		 * <param name = "isInstant">If True, then the current's state Exit logic will be bypassed</param>
		 * <returns>The generated Action</returns>
		 */
		public static ActionStateSet CreateNew (StateMachine stateMachine, string stateName, bool canReEnterCurrent = false, bool isInstant = false)
		{
			ActionStateSet newAction = CreateNew<ActionStateSet> ();
			newAction.stateMachine = stateMachine;
			newAction.TryAssignConstantID (newAction.stateMachine, ref newAction.constantID);
			newAction.chooseStateBy = ChooseStateBy.Name;
			newAction.stateName = stateName;
			newAction.canReEnterCurrent = canReEnterCurrent;
			newAction.isInstant = isInstant;
			return newAction;
		}
		
	}
	
}