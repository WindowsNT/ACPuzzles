/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2024
 *	
 *	"SetStateParameters.cs"
 * 
 *	A component used to set all of a StateMachine State's parameters when run as the result of either entering, updating, or exiting the State
 * 
 */

using UnityEngine;
using System;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace AC
{

	/** A component used to set all of a StateMachine's State parameters when run as the result of either entering, updating, or exiting the State. */
	[AddComponentMenu ("Adventure Creator/ActionList paramaters/Set State parameters")]
	[HelpURL ("https://www.adventurecreator.org/scripting-guide/class_a_c_1_1_set_state_parameters.html")]
	public class SetStateParameters : SetParametersBase
	{

		#region Variables

		[SerializeField] private StateMachine stateMachine;
		[SerializeField] private int stateID;
		private enum StateActionList { OnEnter, OnUpdate, OnExit };
		[SerializeField] private StateActionList stateActionList;

		#endregion


		#region UnityStandards

		protected void OnEnable ()
		{
			switch(stateActionList)
			{
				case StateActionList.OnEnter:
					EventManager.OnStateMachineEnter += _OnStateMachineEnter;
					break;
					
				case StateActionList.OnUpdate:
					EventManager.OnStateMachineUpdate += _OnStateMachineUpdate;
					break;
					
				case StateActionList.OnExit:
					EventManager.OnStateMachineExit += _OnStateMachineExit;
					break;
					
				default:
					break;
			}
		}


		protected void OnDisable ()
		{
			EventManager.OnStateMachineEnter -= _OnStateMachineEnter;
			EventManager.OnStateMachineUpdate -= _OnStateMachineUpdate;
			EventManager.OnStateMachineExit -= _OnStateMachineExit;
		}

		#endregion


		#region CustomEvents
		
		private void _OnStateMachineEnter(StateMachine stateMachine, State state, State previousState)
		{
			if (stateMachine != this.stateMachine || state.ID != stateID) return;
			
			switch(stateMachine.ActionListSource)
			{
				case ActionListSource.InScene:
					AssignParameterValues(state.cutsceneOnEnter);
					break;
					
				case ActionListSource.AssetFile:
					AssignParameterValues(state.actionListAssetOnEnter);
					break;
					
				default:
					break;
			}
		}
		
		
		private void _OnStateMachineUpdate(StateMachine stateMachine, State state)
		{
			if (stateMachine != this.stateMachine || state.ID != stateID) return;
			
			switch(stateMachine.ActionListSource)
			{
				case ActionListSource.InScene:
					AssignParameterValues(state.cutsceneOnUpdate);
					break;
					
				case ActionListSource.AssetFile:
					AssignParameterValues(state.actionListAssetOnUpdate);
					break;
					
				default:
					break;
			}
		}


		private void _OnStateMachineExit(StateMachine stateMachine, State state, State nextState)
		{
			if (stateMachine != this.stateMachine || state.ID != stateID) return;
			
			switch(stateMachine.ActionListSource)
			{
				case ActionListSource.InScene:
					AssignParameterValues(state.cutsceneOnExit);
					break;
					
				case ActionListSource.AssetFile:
					AssignParameterValues(state.actionListAssetOnExit);
					break;
					
				default:
					break;
			}
		}

		#endregion


#if UNITY_EDITOR

		public void ShowGUI ()
		{
			stateMachine = (StateMachine) CustomGUILayout.ObjectField<StateMachine>("State Machine:", stateMachine, true);
			
			if (stateMachine == null)
			{
				return;
			}
				
			State state = null;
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
				stateIndex = EditorGUILayout.Popup("State:", stateIndex, stateMachine.StateLabels);
			}
			
			if (stateIndex >= 0 && stateIndex < stateMachine.States.Count)
			{
				state = stateMachine.States[stateIndex];
				stateID = state.ID;
			}
			
			stateActionList = (StateActionList) EditorGUILayout.EnumPopup("ActionList:", stateActionList);
			switch(stateActionList)
			{
				case StateActionList.OnEnter:
					if (stateMachine.ActionListSource == ActionListSource.InScene)
					{
						if (state.cutsceneOnEnter == null)
						{
							EditorGUILayout.HelpBox("State has no OnEnter cutscene", MessageType.Warning);
						}
						else if (state.cutsceneOnEnter.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnEnter parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.cutsceneOnEnter);
							ShowParametersGUI (state.cutsceneOnEnter.parameters, false);
						}
					}
					else
					{
						if (state.actionListAssetOnEnter == null)
						{
							EditorGUILayout.HelpBox("State has no OnEnter cutscene", MessageType.Warning);
						}
						else if (state.actionListAssetOnEnter.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnEnter parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.actionListAssetOnEnter);
							ShowParametersGUI (state.actionListAssetOnEnter.DefaultParameters, true);
						}
					}
					break;
					
				case StateActionList.OnUpdate:
					if (stateMachine.ActionListSource == ActionListSource.InScene)
					{
						if (state.cutsceneOnUpdate == null)
						{
							EditorGUILayout.HelpBox("State has no OnUpdate cutscene", MessageType.Warning);
						}
						else if (state.cutsceneOnUpdate.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnUpdate parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.cutsceneOnUpdate);
							ShowParametersGUI (state.cutsceneOnUpdate.parameters, false);
						}
					}
					else
					{
						if (state.actionListAssetOnUpdate == null)
						{
							EditorGUILayout.HelpBox("State has no OnUpdate cutscene", MessageType.Warning);
						}
						else if (state.actionListAssetOnUpdate.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnUpdate parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.actionListAssetOnUpdate);
							ShowParametersGUI (state.actionListAssetOnUpdate.DefaultParameters, true);
						}
					}
					break;
					
				case StateActionList.OnExit:
					if (stateMachine.ActionListSource == ActionListSource.InScene)
					{
						if (state.cutsceneOnExit == null)
						{
							EditorGUILayout.HelpBox("State has no OnExit cutscene", MessageType.Warning);
						}
						else if (state.cutsceneOnExit.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnExit parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.cutsceneOnExit);
							ShowParametersGUI (state.cutsceneOnExit.parameters, false);
						}
					}
					else
					{
						if (state.actionListAssetOnExit == null)
						{
							EditorGUILayout.HelpBox("State has no OnExit cutscene", MessageType.Warning);
						}
						else if (state.actionListAssetOnExit.NumParameters == 0)
						{
							EditorGUILayout.HelpBox("State has no OnExit parameters", MessageType.Warning);
						}
						else
						{
							ShowActionListReference (state.actionListAssetOnExit);
							ShowParametersGUI (state.actionListAssetOnExit.DefaultParameters, true);
						}
					}
					break;
					
				default:
					break;
			}
		}
		
		
		protected void ShowActionListReference (Cutscene cutscene)
		{
			if (cutscene)
			{
				EditorGUILayout.BeginHorizontal ();
				EditorGUILayout.LabelField ("Cutscene: " + cutscene.gameObject.name);
				if (GUILayout.Button ("Ping", GUILayout.Width (50f)))
				{
					EditorGUIUtility.PingObject (cutscene);
				}
				EditorGUILayout.EndHorizontal ();
			}
		}


		protected void ShowActionListReference (ActionListAsset actionListAsset)
		{
			if (actionListAsset)
			{
				EditorGUILayout.BeginHorizontal ();
				EditorGUILayout.LabelField ("Asset file: " + actionListAsset);
				if (GUILayout.Button ("Ping", GUILayout.Width (50f)))
				{
					EditorGUIUtility.PingObject (actionListAsset);
				}
				EditorGUILayout.EndHorizontal ();
			}
		}

#endif

	}

}


#if UNITY_EDITOR

namespace AC
{

	[CustomEditor (typeof (SetStateParameters))]
	public class SetStateParametersEditor : Editor
	{

		private SetStateParameters _target;


		public override void OnInspectorGUI ()
		{
			_target = (SetStateParameters) target;

			_target.ShowGUI ();

			UnityVersionHandler.CustomSetDirty (_target);
		}

	}

}

#endif