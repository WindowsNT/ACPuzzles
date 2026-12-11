#if UNITY_EDITOR

using UnityEngine;
using UnityEditor;

namespace AC
{

	[CustomEditor(typeof(StateMachine))]
	[System.Serializable]
	public class StateMachineEditor : Editor
	{

		public override void OnInspectorGUI ()
		{
			StateMachine _target = (StateMachine) target;
			_target.ShowGUI();
			
			if (GUI.changed)
			{
				UnityVersionHandler.CustomSetDirty (_target);
			}
		}
		
	}

}

#endif