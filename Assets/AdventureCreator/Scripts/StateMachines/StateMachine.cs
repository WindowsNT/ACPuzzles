/*
 *
 *	Adventure Creator
 *	by Chris Burton, 2013-2024
 *	
 *	"StateMachine.cs"
 * 
 *	Attach this component to allow definition of multiple States that can be transitioned between and run logic.
 * 
 */
 
using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace AC
{

	/**
	 * This component allows states to be defined, each with their own update and transition logic.  Which State is active can then be set with Actions.
	 */
	[AddComponentMenu("Adventure Creator/Logic/State machine")]
	[HelpURL("https://www.adventurecreator.org/scripting-guide/class_a_c_1_1_state_machine.html")]
	public class StateMachine : MonoBehaviour
	{
		
		#region Variables
		
		/** A List of defined States */
		[field: SerializeField] public List<State> States { get; private set; } = new();
		/** The source of State ActionList logic */
		[field: SerializeField] public ActionListSource ActionListSource { get; private set; }
		/** The ID of the default State */
		[field: SerializeField] public int DefaultStateID { get; private set; }
		
		private State currentState;
		private float timeInCurrentState;
		private State queuedState;

		#endregion


		#region UnityStandards

		private void OnEnable()
		{
			EventManager.OnBeforeLoading += OnBeforeLoading;
			EventManager.OnAfterChangeScene += OnAfterChangeScene;
		}
		
		
		private void OnDisable()
		{
			EventManager.OnBeforeLoading -= OnBeforeLoading;
			EventManager.OnAfterChangeScene -= OnAfterChangeScene;
		}

		#endregion


		#region EventHooks

		private void OnBeforeLoading(SaveFile saveFile)
		{
			currentState = null;
		}
		

		private void OnAfterChangeScene(LoadingGame loadingGame)
		{
			if (currentState == null)
			{
				ChangeState(DefaultStateID, true, true);
			}
		}
		
		
		private void Update()
		{
			if (queuedState == null && currentState != null)
			{
				currentState.Update(this);
				timeInCurrentState += Time.unscaledDeltaTime;
			}
		}
		
		
		private void LateUpdate()
		{
			if (queuedState != null)
			{
				if (!currentState.IsRunningExitLogic())
				{
					ChangeState(queuedState.ID, false, true);
				}
			}
		}
		
		#endregion
		
		
		#region PublicFunctions
		
		/**
		 * <summary>Gets the State with a given ID</summary>
		 * <param name="id">The ID to check for</param>
		 * <returns>The found State, or null otherwise</returns>
		 */
		public State GetState(int id)
		{
			for(int i = 0; i < States.Count; i++)
			{
				if (States[i].ID == id)
				{
					return States[i];
				}
			}
			ACDebug.LogWarning("Invalid state ID " + id, this);
			return null;
		}
		
		
		/**
		 * <summary>Gets the State with a given label</summary>
		 * <param name="label">The label to check for</param>
		 * <returns>The found State, or null otherwise</returns>
		 */
		public State GetState(string label)
		{
			for(int i = 0; i < States.Count; i++)
			{
				if (States[i].label == label)
				{
					return States[i];
				}
			}
			ACDebug.LogWarning("Invalid state name " + label, this);
			return null;
		}
		
		
		/**
		 * <summary>Changes which state is currently active</summary>
		 * <param name="stateLabel">The label of the new State</param>
		 * <param name="canReEnterCurrent">If True, and the new state is also the current one, then the state will be exited and re-entered</param>
		 * <param name="isInstant">If True, then the current State's exit logic will be bypassed and the next state will be set this frame</param>
		 */
		public void ChangeState(string stateLabel, bool canReEnterCurrent, bool isInstant)
		{
			var newState = GetState(stateLabel);
			if (newState == null) return;
			
			ChangeState(newState, canReEnterCurrent, isInstant);
		}
		
		
		/**
		 * <summary>Changes which state is currently active</summary>
		 * <param name="stateID">The ID of the new State</param>
		 * <param name="canReEnterCurrent">If True, and the new state is also the current one, then the state will be exited and re-entered</param>
		 * <param name="isInstant">If True, then the current State's exit logic will be bypassed and the next state will be set this frame</param>
		 */
		public void ChangeState(int stateID, bool canReEnterCurrent, bool isInstant)
		{
			var newState = GetState(stateID);
			if (newState == null) return;

			ChangeState(newState, canReEnterCurrent, isInstant);
		}
		
		#endregion
		
		
		#region PrivateFunctions
		
		private void ChangeState(State newState, bool canReEnterCurrent, bool isInstant)
		{
			if (!canReEnterCurrent && currentState != null && newState == currentState) return;
			if (newState == null) return;
			
			var oldState = currentState;
			queuedState = null;
			currentState?.OnExit(this, isInstant, newState);
			
			if (!isInstant)
			{
				queuedState = newState;
			}
			else
			{
				currentState = newState;
				timeInCurrentState = 0f;
				currentState.OnEnter(this, oldState);
			}
		}
		
		#endregion


		#region Editor
		
#if UNITY_EDITOR

		private bool showStatesList = true;
		private bool showSelectedState = true;
		private Vector2 scrollPos;
		private int selectedIndex;
		private int sideMenuIndex;

		public void ShowGUI()
		{
			CustomGUILayout.Header ("Properties");
			CustomGUILayout.BeginVertical ();
			ActionListSource = (ActionListSource) CustomGUILayout.EnumPopup ("ActionList source:", ActionListSource, string.Empty, "The source of ActionLists that run for each State.");
			CustomGUILayout.EndVertical();
			
			showStatesList = CustomGUILayout.ToggleHeader (showStatesList, "States");
			CustomGUILayout.BeginVertical ();
			if (showStatesList)
			{
				scrollPos = EditorGUILayout.BeginScrollView (scrollPos);
				for (int i = 0; i < States.Count; i++)
				{
					if (States[i] == null) continue;

					EditorGUILayout.BeginHorizontal ();

					var label = States[i].EditorLabel;
					if (DefaultStateID == States[i].ID) label += " (DEFAULT)";
					if (GUILayout.Toggle (selectedIndex == i, label, "Button"))
					{
						if (selectedIndex != i)
						{
							DeactivateAllStates ();
							ActivateState (i);
						}
					}

					if (GUILayout.Button (string.Empty, CustomStyles.IconCog))
					{
						SideMenu(i);
					}

					EditorGUILayout.EndHorizontal ();
				}

				EditorGUILayout.EndScrollView ();

				EditorGUILayout.Space ();
				EditorGUILayout.Space ();

				EditorGUILayout.BeginHorizontal ();
				
				if (GUILayout.Button("Create new state"))
				{
					Undo.RecordObject (this, "Create new state");

					State newState = new(GetUniqueID ());
					States.Add (newState);

					if (States.Count > 1)
					{
						DeactivateAllStates ();
						ActivateState (States.Count-1);
					}
				}

				EditorGUILayout.EndHorizontal ();
			}

			CustomGUILayout.EndVertical ();
			EditorGUILayout.Space ();

			if (selectedIndex >= 0 && selectedIndex < States.Count)
			{
				if (States[selectedIndex] == null) return;

				showSelectedState = CustomGUILayout.ToggleHeader (showSelectedState, "State #" + States[selectedIndex].ID + ": " + States[selectedIndex].label);
				if (showSelectedState)
				{
					CustomGUILayout.BeginVertical ();
					States[selectedIndex].ShowGUI (this);
					CustomGUILayout.EndVertical ();
				}
			}
			
			if (Application.isPlaying)
			{
				EditorGUILayout.Space();
				EditorGUILayout.HelpBox("Current state: " + (currentState != null ? currentState.EditorLabel : "None"), MessageType.Info);
			}
		}
		
		
		private void DeactivateAllStates ()
		{
			selectedIndex = -1;
		}


		private void ActivateState (int index)
		{
			selectedIndex = index;
			EditorGUIUtility.editingTextField = false;
		}
		
		
		private void SideMenu (int index)
		{
			GenericMenu menu = new();
			sideMenuIndex = index;

			if (States.Count > 0)
			{
				if (States[sideMenuIndex].ID != DefaultStateID)
				{
					menu.AddItem (new GUIContent ("Set as default"), false, Callback, "Set as default");
					menu.AddSeparator (string.Empty);
				}
				menu.AddItem (new GUIContent ("Delete"), false, Callback, "Delete");
			}
			if (sideMenuIndex > 0 || sideMenuIndex < States.Count - 1)
			{
				menu.AddSeparator (string.Empty);
			}
			if (sideMenuIndex > 0)
			{
				menu.AddItem (new GUIContent ("Re-arrange/Move to top"), false, Callback, "Move to top");
				menu.AddItem (new GUIContent ("Re-arrange/Move up"), false, Callback, "Move up");
			}
			if (sideMenuIndex < States.Count - 1)
			{
				menu.AddItem (new GUIContent ("Re-arrange/Move down"), false, Callback, "Move down");
				menu.AddItem (new GUIContent ("Re-arrange/Move to bottom"), false, Callback, "Move to bottom");
			}

			menu.ShowAsContext ();
		}
		
		
		private void Callback (object obj)
		{
			if (sideMenuIndex >= 0 && sideMenuIndex < States.Count)
			{
				switch (obj.ToString ())
				{
					case "Set as default":
						Undo.RegisterCompleteObjectUndo (this, "Set default state");
						DefaultStateID = States[sideMenuIndex].ID;
						break;
						
					case "Delete":
						Undo.RegisterCompleteObjectUndo (this, "Delete state");
						if (sideMenuIndex == selectedIndex)
						{
							DeactivateAllStates();
						}
						States.RemoveAt (sideMenuIndex);
						break;

					case "Move up":
						Undo.RecordObject (this, "Move state up");
						States = SwapStates (States, sideMenuIndex, sideMenuIndex - 1);
						break;

					case "Move down":
						Undo.RecordObject (this, "Move state down");
						States = SwapStates (States, sideMenuIndex, sideMenuIndex + 1);
						break;

					case "Move to top":
						Undo.RecordObject (this, "Move state to top");
						States = MoveStateToTop (States, sideMenuIndex);
						break;

					case "Move to bottom":
						Undo.RecordObject (this, "Move state to bottom");
						States = MoveStateToBottom (States, sideMenuIndex);
						break;

					default:
						break;
				}
			}

			sideMenuIndex = -1;
			EditorUtility.SetDirty (this);
			
			static List<State> SwapStates (List<State> list, int a1, int a2)
			{
				var temp = list[a1];
				list[a1] = list[a2];
				list[a2] = temp;
				return list;
			}

			static List<State> MoveStateToTop (List<State> list, int a1)
			{
				var temp = list[a1];
				list.Insert (0, temp);
				list.RemoveAt (a1 + 1);
				return list;
			}

			static List<State> MoveStateToBottom (List<State> list, int a1)
			{
				var temp = list[a1];
				list.Add (temp);
				list.RemoveAt (a1);
				return list;
			}
		}
		
		
		private int GetUniqueID ()
		{
			List<int> idArray = new List<int> ();
			foreach (var state in States)
			{
				if (state == null) continue;
				idArray.Add (state.ID);
			}
			idArray.Sort ();

			int newID = 0;

			foreach (int _id in idArray)
			{
				if (newID == _id)
					newID++;
			}
			return newID;
		}
		
		
		public string[] StateLabels
		{
			get
			{
				string[] labels = new string[States.Count];
				for (int i = 0; i < labels.Length; i++)
				{
					labels[i] = States[i].EditorLabel;
				}
				return labels;
			}
		}
		
#endif
		
		#endregion
		
		
		#region GetSet
		
		public State CurrentState => currentState;
		public float TimeInCurrentState => currentState != null ? timeInCurrentState : 0f;
		
		#endregion
		
	}

}