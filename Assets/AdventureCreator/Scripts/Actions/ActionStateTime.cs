/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2026
 *	
 *	"ActionStateTime.cs"
 * 
 *	Checks how long a State Machine has been in its current State for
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
	public class ActionStateTime : ActionCheck
	{
		
		public int constantID = 0;
		public int parameterID = -1;
		public StateMachine stateMachine;
		protected StateMachine runtimeStateMachine;
		
		public float minTime;
		public int minTimeParameterID = -1;
		
		public int outputParameterID = -1;
		protected ActionParameter runtimeSelectedOutputParameter;
		

		public override ActionCategory Category { get { return ActionCategory.StateMachine; }}
		public override string Title { get { return "Check time"; }}
		public override string Description { get { return "Checks how long a State Machine has been in its current State for"; }}
		
		
		public override void AssignValues (List<ActionParameter> parameters)
		{
			runtimeStateMachine = AssignFile(parameters, parameterID, constantID, stateMachine);
			minTime = AssignFloat(parameters, minTimeParameterID, minTime);
			runtimeSelectedOutputParameter = GetParameterWithID (parameters, outputParameterID);
		}
		
		
		public override bool CheckCondition ()
		{
			if (runtimeStateMachine == null) return false;
			
			if (runtimeSelectedOutputParameter != null && runtimeSelectedOutputParameter.parameterType == ParameterType.Float)
			{
				runtimeSelectedOutputParameter.SetValue(runtimeStateMachine.TimeInCurrentState);
			}
			
			return runtimeStateMachine.TimeInCurrentState >= minTime;
		}

		
		#if UNITY_EDITOR
		
		public override void ShowGUI (List<ActionParameter> parameters)
		{
			ComponentField ("State machine:", ref stateMachine, ref constantID, parameters, ref parameterID);
			FloatField ("Minimum time (s):", ref minTime, parameters, ref minTimeParameterID);
			
			outputParameterID = ChooseParameterGUI ("Send to parameter:", parameters, outputParameterID, ParameterType.Float);
		}


		public override void AssignConstantIDs (bool saveScriptsToo, bool fromAssetFile)
		{
			constantID = AssignConstantID<StateMachine> (stateMachine, constantID, parameterID);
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
		 * <summary>Creates a new instance of the 'StateMachine: Check time' Action</summary>
		 * <param name = "stateMachine">The StateMachine component to affect</param>
		 * <param name = "minTime">The minimum time value to check for</param>
		 * <returns>The generated Action</returns>
		 */
		public static ActionStateTime CreateNew (StateMachine stateMachine, float minTime)
		{
			ActionStateTime newAction = CreateNew<ActionStateTime> ();
			newAction.stateMachine = stateMachine;
			newAction.TryAssignConstantID (newAction.stateMachine, ref newAction.constantID);
			newAction.minTime = minTime;
			return newAction;
		}
		
	}
	
}