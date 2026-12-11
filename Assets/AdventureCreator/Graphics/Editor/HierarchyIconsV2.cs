#if UNITY_6000_6_OR_NEWER && UNITY_EDITOR

using Unity.Hierarchy;
using Unity.Hierarchy.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UIElements;

namespace AC
{
	
	partial class HierarchyIconsV2
	{
		
		#region Variables

		private const string k_ColumnId = "GameObject/AC";
		private const string IconRowUssClass = "component-icon-row";
		private const string ComponentIconUssClass = "component-icon";
		
		private readonly static ObjectPool<Image> s_ImagePool = new(() => new Image());
		
		#endregion
		
		
		#region UnityStandards

		[InitializeOnLoadMethod]
		static void Initialize()
		{
			HierarchyWindow.BindView += OnBindView;
		}


		[HierarchyViewColumnDescriptor(k_ColumnId)]
		internal static void CreateColumnDesc(HierarchyViewColumnDescriptor desc)
		{
			desc.Title = "AC";
			desc.Tooltip = "Show AC icons";
			desc.DefaultPriority = 1000;
			desc.DefaultWidth = 28;
		}


		[HierarchyViewCellDescriptor(k_ColumnId, typeof(HierarchyGameObjectHandler))]
		internal static void CreateGameObjectCellDesc(HierarchyViewCellDescriptor desc)
		{
			desc.BindCell = cell =>
			{
				var handler = (HierarchyGameObjectHandler)cell.Handler;
				var go = handler.GetGameObject(cell.Node);
				
				var components = new Component[2] { go.GetComponent<ConstantID>(), go.GetComponent<ActionList>() };
				var iconRow = cell.Q(className: IconRowUssClass);
				if (iconRow == null)
				{
					iconRow = new VisualElement();
					iconRow.AddToClassList(IconRowUssClass);
					iconRow.style.flexDirection = FlexDirection.Row;
					cell.Add(iconRow);
				}
				else
				{
					iconRow.Query<Image>(className: ComponentIconUssClass).ForEach(el =>
					{
						el.RemoveFromHierarchy();
						s_ImagePool.Release(el);
					});
				}

				foreach (var comp in components)
				{
					if (comp == null) continue;
					
					var icon = FindTextureForComponentType(comp);
					if (!icon)
						continue;

					var iconEl = s_ImagePool.Get();
					iconEl.AddToClassList(ComponentIconUssClass);
					iconEl.image = icon;
					iconEl.RegisterCallback<PointerDownEvent, Component>(ComponentIcon_OnPointerDown, comp);
					iconRow.Add(iconEl);
				}

				cell.IsDefaultValue = false;
			};
		}
		
		#endregion
		
		
		#region PrivateFunctions
		
		private static void OnBindView(HierarchyWindow window, HierarchyView view)
		{
			view.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(ACEditorPrefs.InstallPath + "/Graphics/Editor/HierarchyIcons.uss"));
		}


		private static void ComponentIcon_OnPointerDown(PointerDownEvent evt, Component component)
		{
			if (component is ActionList actionList)
			{
				ActionListEditorWindow.Init(actionList);
			}
		}

		
		private static Texture2D FindTextureForComponentType(Component component)
		{
			if (component is ConstantID)
			{
				return AssetDatabase.LoadAssetAtPath<Texture2D>(ACEditorPrefs.InstallPath + "/Graphics/Textures/save.png");
			}
			if (component is ActionList)
			{
				return AssetDatabase.LoadAssetAtPath<Texture2D>(ACEditorPrefs.InstallPath + "/Graphics/Textures/nodes.png");
			}
			return null;
		}
		
		#endregion
		
	}
	
}

#endif