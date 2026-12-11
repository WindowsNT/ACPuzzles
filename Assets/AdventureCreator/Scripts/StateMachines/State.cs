/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2024
 *	
 *	"State.cs"
 * 
 *	A single state within a StateMachine.  It can be assigned OnEnter, Update, and OnExit logic.
 * 
 */
 
using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace AC
{

	/** A single state within a StateMachine.  It can be assigned OnEnter, Update, and OnExit logic. */
	[Serializable]
	public class State
	{
		
		#region Variables
		
		/** A unique identifier */
		public int ID;
		/** A label identifier, not guaranteed to be unique */
		public string label;
		/** A delay, in seconds, to apply in between calls to run the Update logic. This delay will only take effect once any currently-running logic has ended */
		public float updateLoopDelay;
		
		/** The Cutscene to run when entering the state, if the StateMachine's ActionListSource = ActionListSource.InScene */
		public Cutscene cutsceneOnEnter;
		/** The Cutscene to run when update the state, if the StateMachine's ActionListSource = ActionListSource.InScene */
		public Cutscene cutsceneOnUpdate;
		/** The Cutscene to run when exiting the state, if the StateMachine's ActionListSource = ActionListSource.InScene */
		public Cutscene cutsceneOnExit;
		
		/** The ActionListAsset to run when entering the state, if the StateMachine's ActionListSource = ActionListSource.AssetFile */
		public ActionListAsset actionListAssetOnEnter;
		/** The ActionListAsset to run when updating the state, if the StateMachine's ActionListSource = ActionListSource.AssetFile */
		public ActionListAsset actionListAssetOnUpdate;
		/** The ActionListAsset to run when exiting the state, if the StateMachine's ActionListSource = ActionListSource.AssetFile */
		public ActionListAsset actionListAssetOnExit;
		
		private float timeSinceUpdate;
		
		#endregion
		
		
		#region Constructors
		
		/** The default constructor */
		public State(int id)
		{
			ID = id;
		}
		
		#endregion
		
		
		#region PublicFunctions
		
		/**
		 * <summary>Called when the State is entered</summary>
		 * <param name="stateMachine">The StateMachine it is a part of</param>
		 * <param name="oldState">The previous State</param>
		 */ 
		public void OnEnter(StateMachine stateMachine, State oldState)
		{
			if (KickStarter.eventManager)
			{
				KickStarter.eventManager.Call_OnStateMachineEnter(stateMachine, this, oldState);
			}
			
			timeSinceUpdate = 0f;
			RunActionList(stateMachine, cutsceneOnEnter, actionListAssetOnEnter);
		}
		
		
		/**
		 * <summary>Called when the State is exited</summary>
		 * <param name="stateMachine">The StateMachine it is a part of</param>
		 * <param name="nextState">The next State</param>
		 */ 
		public void OnExit(StateMachine stateMachine, bool isInstant, State nextState)
		{
			if (KickStarter.eventManager)
			{
				KickStarter.eventManager.Call_OnStateMachineExit(stateMachine, this, nextState);
			}
			
			if (!isInstant)
			{
				RunActionList(stateMachine, cutsceneOnExit, actionListAssetOnExit);
			}
		}
		
		
		/**
		 * <summary>Called when the State is updated</summary>
		 * <param name="stateMachine">The StateMachine it is a part of</param>
		 */ 
		public void Update(StateMachine stateMachine)
		{
			if (IsRunningAnyLogic()) return;
			
			timeSinceUpdate += Time.unscaledDeltaTime;
			if (timeSinceUpdate >= updateLoopDelay)
			{
				timeSinceUpdate = 0f;
				if (KickStarter.eventManager)
				{
					KickStarter.eventManager.Call_OnStateMachineUpdate(stateMachine, this);
				}
				RunActionList(stateMachine, cutsceneOnUpdate, actionListAssetOnUpdate);
			}
		}
		
		
		/** Checks if its OnEnter ActionList is currently running */
		public bool IsRunningEnterLogic()
		{
			if (cutsceneOnEnter)
			{
				if (KickStarter.actionListManager == null) return false;
				return KickStarter.actionListManager.IsListRunning(cutsceneOnEnter);
			}
			if (actionListAssetOnEnter)
			{
				if (KickStarter.actionListAssetManager == null) return false;
				return KickStarter.actionListAssetManager.IsListRunning(actionListAssetOnEnter);
			}
			return false;
		}
		
		
		/** Checks if its OnUpdate ActionList is currently running */
		public bool IsRunningUpdateLogic()
		{
			if (cutsceneOnUpdate)
			{
				if (KickStarter.actionListManager == null) return false;
				return KickStarter.actionListManager.IsListRunning(cutsceneOnUpdate);
			}
			if (actionListAssetOnUpdate)
			{
				if (KickStarter.actionListAssetManager == null) return false;
				return KickStarter.actionListAssetManager.IsListRunning(actionListAssetOnUpdate);
			}
			return false;
		}
		
		
		/** Checks if its OnExit ActionList is currently running */
		public bool IsRunningExitLogic()
		{
			if (cutsceneOnExit)
			{
				if (KickStarter.actionListManager == null) return false;
				return KickStarter.actionListManager.IsListRunning(cutsceneOnExit);
			}
			if (actionListAssetOnExit)
			{
				if (KickStarter.actionListAssetManager == null) return false;
				return KickStarter.actionListAssetManager.IsListRunning(actionListAssetOnExit);
			}
			return false;
		}
		
		
		/** Checks if any of its logic is currently running */
		public bool IsRunningAnyLogic()
		{
			return IsRunningEnterLogic() || IsRunningUpdateLogic() || IsRunningExitLogic();
		}
		
		#endregion
		
		
		#region PrivateFunctions
		
		private void RunActionList(StateMachine stateMachine, Cutscene cutscene, ActionListAsset actionListAsset)
		{
			switch (stateMachine.ActionListSource)
			{
				case ActionListSource.InScene:
				{
					if (cutscene == null) return;
					cutscene.Interact();
					break;
				}
					
				case ActionListSource.AssetFile:
				{
					if (actionListAsset == null) return;
					actionListAsset.Interact();
					break;
				}
					
				default:
					break;
			}
		}
		
		#endregion
		
		
		#region Editor
		
#if UNITY_EDITOR

		public string EditorLabel
		{
			get
			{
				return ID.ToString() + ": " + (string.IsNullOrEmpty(label) ? "(Untitled)" : label);
			}
		}
		

		public void ShowGUI(StateMachine stateMachine)
		{
			label = EditorGUILayout.TextField("Label:", label);
			updateLoopDelay = EditorGUILayout.FloatField("Update loop delay (s):", updateLoopDelay);
			
			EditorGUILayout.Space();
			CustomGUILayout.DrawUILine();
			
			switch (stateMachine.ActionListSource)
			{
				case ActionListSource.AssetFile:
					EditorGUILayout.BeginHorizontal();
					actionListAssetOnEnter = ActionListAssetMenu.AssetGUI("ActionList on enter:", actionListAssetOnEnter, label + "_OnEnter", string.Empty, "The ActionListAsset to run when the state is entered", OnAutoCreateActionList);
					cutsceneOnEnter = null;
					if (actionListAssetOnEnter && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListEditorWindow.Init (actionListAssetOnEnter);
					}
					EditorGUILayout.EndHorizontal();
					
					EditorGUILayout.BeginHorizontal();
					actionListAssetOnUpdate = ActionListAssetMenu.AssetGUI("ActionList on update:", actionListAssetOnUpdate, label + "_OnUpdate", string.Empty, "The ActionListAsset to run when the state is updated", OnAutoCreateActionList);
					cutsceneOnUpdate = null;
					if (actionListAssetOnUpdate && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListEditorWindow.Init (actionListAssetOnUpdate);
					}
					EditorGUILayout.EndHorizontal();
					
					EditorGUILayout.BeginHorizontal();
					actionListAssetOnExit = ActionListAssetMenu.AssetGUI("ActionList on exit:", actionListAssetOnExit, label + "_OnExit", string.Empty, "The ActionListAsset to run when the state is exited", OnAutoCreateActionList);
					cutsceneOnExit = null;
					if (actionListAssetOnExit && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListEditorWindow.Init (actionListAssetOnExit);
					}
					EditorGUILayout.EndHorizontal();
					break;
				
				case ActionListSource.InScene:
					EditorGUILayout.BeginHorizontal ();
					cutsceneOnEnter = CustomGUILayout.AutoCreateField("Cutscene on enter:", cutsceneOnEnter, () => AutoCreateCutscene(stateMachine, "_OnEnter"), string.Empty, "The Cutscene to run when the state is entered");
					if (cutsceneOnEnter && ActionListAssetMenu.showALEditor != null && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListAssetMenu.showALEditor.Invoke(cutsceneOnEnter);
					}
					EditorGUILayout.EndHorizontal ();
					
					EditorGUILayout.BeginHorizontal ();
					cutsceneOnUpdate = CustomGUILayout.AutoCreateField("Cutscene on update:", cutsceneOnUpdate, () => AutoCreateCutscene(stateMachine, "_OnUpdate"), string.Empty, "The Cutscene to run when the state is updated");
					if (cutsceneOnUpdate && ActionListAssetMenu.showALEditor != null && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListAssetMenu.showALEditor.Invoke(cutsceneOnUpdate);
					}
					EditorGUILayout.EndHorizontal ();
					
					EditorGUILayout.BeginHorizontal ();
					cutsceneOnExit = CustomGUILayout.AutoCreateField("Cutscene on exit:", cutsceneOnExit, () => AutoCreateCutscene(stateMachine, "_OnExit"), string.Empty, "The Cutscene to run when the state is exited");
					if (cutsceneOnExit && ActionListAssetMenu.showALEditor != null && GUILayout.Button (string.Empty, CustomStyles.IconNodes))
					{
						ActionListAssetMenu.showALEditor.Invoke(cutsceneOnExit);
					}
					EditorGUILayout.EndHorizontal ();
					break;
					
				default:
					break;
			}
		}
		
		
		private Cutscene AutoCreateCutscene (StateMachine stateMachine, string labelSuffix)
		{
			GameObject newObject = new GameObject (label + labelSuffix);
			newObject.transform.SetParent(stateMachine.transform);
			Cutscene newCutscene = newObject.AddComponent <Cutscene>();
			
			EditorGUIUtility.PingObject (newCutscene.gameObject);
			return newCutscene;
		}


		private void OnAutoCreateActionList (ActionListAsset actionListAsset)
		{}

#endif
		
		#endregion
		
	}

}