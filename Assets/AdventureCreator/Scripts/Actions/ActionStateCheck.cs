/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2026
 *	
 *	"ActionStateCheck.cs"
 * 
 *	Checks which State a StateMachine is currently in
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
	public class ActionStateCheck : ActionCheck
	{
		
		public int constantID = 0;
		public int parameterID = -1;
		public StateMachine stateMachine;
		protected StateMachine runtimeStateMachine;
		
		public ActionStateSet.ChooseStateBy chooseStateBy;
		
		public int stateID;
		public string stateName;
		public int stateIDParameterID = -1;


		public override ActionCategory Category { get { return ActionCategory.StateMachine; }}
		public override string Title { get { return "Check state"; }}
		public override string Description { get { return "Checks which state a State Machine is currently in."; }}
		
		
		public override void AssignValues (List<ActionParameter> parameters)
		{
			runtimeStateMachine = AssignFile(parameters, parameterID, constantID, stateMachine);
			
			switch (chooseStateBy)
			{
				case ActionStateSet.ChooseStateBy.ID:
					stateID = AssignInteger(parameters, stateIDParameterID, stateID);
					break;
					
				default:
					stateName = AssignString(parameters, stateIDParameterID, stateName);
					break;
			}
		}
		
		
		public override bool CheckCondition ()
		{
			if (runtimeStateMachine == null || runtimeStateMachine.CurrentState == null) return false;

			return chooseStateBy switch
			{
				ActionStateSet.ChooseStateBy.ID => runtimeStateMachine.CurrentState.ID == stateID,
				_ => runtimeStateMachine.CurrentState.label == stateName,
			};
		}

		
		#if UNITY_EDITOR
		
		public override void ShowGUI (List<ActionParameter> parameters)
		{
			ComponentField ("State machine:", ref stateMachine, ref constantID, parameters, ref parameterID);

			if (stateMachine)
			{
				chooseStateBy = ActionStateSet.ChooseStateBy.ID;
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
				chooseStateBy = (ActionStateSet.ChooseStateBy) EditorGUILayout.EnumPopup ("Choose state by:", chooseStateBy);
				switch(chooseStateBy)
				{
					case ActionStateSet.ChooseStateBy.ID:
						IntField("State ID:", ref stateID, parameters, ref stateIDParameterID);
						break;
						
					default:
						TextField("State name:", ref stateName, parameters, ref stateIDParameterID);
						break;
				}
			}
		}


		public override void AssignConstantIDs (bool saveScriptsToo, bool fromAssetFile)
		{
			constantID = AssignConstantID(stateMachine, constantID, parameterID);
		}

		
		public override string SetLabel ()
		{
			if (stateMachine != null && stateIDParameterID < 0)
			{
				return stateMachine.gameObject.name + " " + stateID;
			}
			if (chooseStateBy == ActionStateSet.ChooseStateBy.Name && stateIDParameterID > 0)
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
		
		
		protected override string GetSocketLabel (int index)
		{
			if (index == 0)
			{
				return "If state is active:";
			}
			return "If state is inactive:";
		}
		
		#endif


		/**
		 * <summary>Creates a new instance of the 'StateMachine: Check state' Action</summary>
		 * <param name = "stateMachine">The StateMachine component to affect</param>
		 * <param name = "stateID">The ID of the state to check for</param>
		 * <returns>The generated Action</returns>
		 */
		public static ActionStateCheck CreateNew (StateMachine stateMachine, int stateID)
		{
			ActionStateCheck newAction = CreateNew<ActionStateCheck> ();
			newAction.stateMachine = stateMachine;
			newAction.TryAssignConstantID (newAction.stateMachine, ref newAction.constantID);
			newAction.chooseStateBy = ActionStateSet.ChooseStateBy.ID;
			newAction.stateID = stateID;
			return newAction;
		}
		
		
		/**
		 * <summary>Creates a new instance of the 'StateMachine: Check state' Action</summary>
		 * <param name = "stateMachine">The StateMachine component to affect</param>
		 * <param name = "stateName">The name of the state to check for</param>
		 * <returns>The generated Action</returns>
		 */
		public static ActionStateCheck CreateNew (StateMachine stateMachine, string stateName)
		{
			ActionStateCheck newAction = CreateNew<ActionStateCheck> ();
			newAction.stateMachine = stateMachine;
			newAction.TryAssignConstantID (newAction.stateMachine, ref newAction.constantID);
			newAction.chooseStateBy = ActionStateSet.ChooseStateBy.Name;
			newAction.stateName = stateName;
			return newAction;
		}
		
	}
	
}