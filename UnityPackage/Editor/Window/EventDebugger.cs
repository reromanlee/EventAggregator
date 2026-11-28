using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UIElements;

namespace reromanlee.EventAggregator.Editor
{
    /// <summary>
    /// Virtualized live trace window inspecting every <see cref="EventBus"/> in the editor session: publishers,
    /// delivered listeners, chain depth, and bus filters. Records only while open and enabled.
    /// </summary>
    internal sealed class EventDebugger : EditorWindow
    {
        private const string WindowTitle = "Event Debugger";
        private const string AllBusesChoice = "All Buses";
        private const string DisposedSuffix = " (disposed)";

        // Resolved by GUID so assets load identically across registry, git, embedded, and upgraded layouts.
        private const string StyleSheetGuid = "3ade6b81fed3c69479eedbf8d28fece4";
        private const string IconForLightSkinGuid = "7231dbdc248b6ee44ab6c50fd0fad9e8";
        private const string IconForDarkSkinGuid = "1df4d2c5ce9f8da4d81e426bef126369";

        private const int MaximumRowCount = EventBusDebugger.Capacity;
        private const int TrimChunkSize = MaximumRowCount / 10;
        private const long PollIntervalMilliseconds = 100;
        private const float RowHeightPixels = 20f;
        private const float MinimumWindowWidthPixels = 480f;
        private const float MinimumWindowHeightPixels = 200f;

        // One sample per digit to size the time column for the widest glyph in proportional editor fonts.
        private static readonly string[] TimeWidthSamples =
        {
            "00:00:00.000", "11:11:11.111", "22:22:22.222", "33:33:33.333", "44:44:44.444",
            "55:55:55.555", "66:66:66.666", "77:77:77.777", "88:88:88.888", "99:99:99.999",
        };

        // Serialized across domain reloads and editor restarts.
        [SerializeField] private string selectedBusName = AllBusesChoice;
        [SerializeField] private string searchText = string.Empty;
        [SerializeField] private bool isRecordingEnabled = true;
        [FormerlySerializedAs("clearOnPlay")]
        [SerializeField] private bool shouldClearOnPlay = true;

        private readonly List<EventBusDebugger.TraceEntry> retainedEntries = new();
        private readonly List<EventBusDebugger.TraceEntry> visibleEntries = new();
        private readonly List<EventBusDebugger.TraceEntry> pendingEntries = new();
        private readonly List<EventBusDebugger.BusSnapshot> buses = new();

        // Retains bus names seen in the session so historical rows keep filtering after hub pruning.
        private readonly Dictionary<int, string> busNamesById = new();
        private readonly List<(string Name, bool IsDisposed)> busMenuItems = new();
        private readonly List<(string Name, bool IsDisposed)> nextBusMenuItems = new();

        private ListView listView;
        private ScrollView scrollView;
        private ToolbarMenu busMenu;
        private Label emptyLabel;
        private Label timeProbe;
        private float timeColumnWidthPixels;

        // Follow intent mutates strictly on user scrolling, never on layout geometry callbacks.
        private bool isFollowing = true;
        private bool isScrollingProgrammatically;

        private bool isRecorderActive;
        private int lastVersion = -1;
        private int lastClearCount = -1;
        private long lastSequence = -1;

        [MenuItem("Window/Analysis/Event Debugger")]
        public static void ShowWindow()
        {
            GetWindow<EventDebugger>();
        }

        private void OnEnable()
        {
            Texture2D icon = LoadAsset<Texture2D>(EditorGUIUtility.isProSkin ? IconForDarkSkinGuid : IconForLightSkinGuid);
            titleContent = new GUIContent(WindowTitle, icon);
            minSize = new Vector2(MinimumWindowWidthPixels, MinimumWindowHeightPixels);
            SetRecorderActive(isRecordingEnabled);
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            SetRecorderActive(false);
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            StyleSheet styleSheet = LoadAsset<StyleSheet>(StyleSheetGuid);
            if (styleSheet != null)
            {
                root.styleSheets.Add(styleSheet);
            }
            root.AddToClassList("event-debugger");
            root.AddToClassList(EditorGUIUtility.isProSkin ? "event-debugger--dark" : "event-debugger--light");

            root.Add(CreateToolbar());

            VisualElement body = new();
            body.AddToClassList("event-debugger__body");
            root.Add(body);

            listView = new ListView(visibleEntries, RowHeightPixels, () => new TraceRow(), BindRow)
            {
                selectionType = SelectionType.None,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
            };
            listView.AddToClassList("event-debugger__list");
            body.Add(listView);
            scrollView = listView.Q<ScrollView>();
            scrollView.verticalScroller.valueChanged += OnScrolled;
            scrollView.contentViewport.RegisterCallback<GeometryChangedEvent>(OnListGeometryChanged);
            scrollView.contentContainer.RegisterCallback<GeometryChangedEvent>(OnListGeometryChanged);

            emptyLabel = new Label { pickingMode = PickingMode.Ignore };
            emptyLabel.AddToClassList("event-debugger__empty");
            body.Add(emptyLabel);

            timeProbe = new Label(TimeWidthSamples[0]) { pickingMode = PickingMode.Ignore };
            timeProbe.AddToClassList("trace-row__time");
            timeProbe.AddToClassList("event-debugger__time-probe");
            timeProbe.RegisterCallback<GeometryChangedEvent>(OnTimeProbeGeometryChanged);
            body.Add(timeProbe);

            ResetRows();
            root.schedule.Execute(Poll).Every(PollIntervalMilliseconds);
        }

        private Toolbar CreateToolbar()
        {
            Toolbar toolbar = new();
            toolbar.Add(new ToolbarButton(OnClearClicked) { text = "Clear", tooltip = "Discard all recorded events." });

            ToolbarToggle clearOnPlayToggle = new()
            {
                text = "Clear on Play",
                value = shouldClearOnPlay,
                tooltip = "Discard recorded events when entering Play Mode.",
            };
            clearOnPlayToggle.RegisterValueChangedCallback(change => shouldClearOnPlay = change.newValue);
            toolbar.Add(clearOnPlayToggle);

            ToolbarToggle recordToggle = new()
            {
                text = "Record",
                value = isRecordingEnabled,
                tooltip = "Capture publishes and deliveries. Paused buses skip all tracing work.",
            };
            recordToggle.RegisterValueChangedCallback(change =>
            {
                isRecordingEnabled = change.newValue;
                SetRecorderActive(isRecordingEnabled);
                UpdateEmptyLabel();
            });
            toolbar.Add(recordToggle);

            VisualElement spacer = new();
            spacer.AddToClassList("event-debugger__spacer");
            toolbar.Add(spacer);

            ToolbarSearchField searchField = new() { tooltip = "Filter by event, publisher or listener name." };
            searchField.SetValueWithoutNotify(searchText);
            searchField.AddToClassList("event-debugger__search");
            searchField.RegisterValueChangedCallback(change =>
            {
                searchText = change.newValue ?? string.Empty;
                RebuildVisibleEntries(scrollToBottom: true);
            });
            toolbar.Add(searchField);

            busMenu = new ToolbarMenu { text = selectedBusName, tooltip = "Show events of one bus, or of all buses." };
            busMenu.AddToClassList("event-debugger__bus-menu");
            toolbar.Add(busMenu);
            return toolbar;
        }

        private void SetRecorderActive(bool isActive)
        {
            if (isActive == isRecorderActive)
            {
                return;
            }
            isRecorderActive = isActive;
            if (isActive)
            {
                EventBusDebugger.AddRecorder();
            }
            else
            {
                EventBusDebugger.RemoveRecorder();
            }
        }

        private void OnClearClicked()
        {
            EventBusDebugger.Clear();
            ResetRows();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            // Clear before Play Mode starts so initial Awake/OnEnable publishes are retained.
            if (change != PlayModeStateChange.ExitingEditMode || !shouldClearOnPlay)
            {
                return;
            }

            EventBusDebugger.Clear();
            if (listView != null)
            {
                ResetRows();
            }
        }

        private void Poll()
        {
            int version = EventBusDebugger.Version;
            if (version == lastVersion)
            {
                return;
            }
            lastVersion = version;

            if (EventBusDebugger.ClearCount != lastClearCount)
            {
                ResetRows();
                return;
            }
            RefreshBuses();
            AppendNewEntries();
        }

        private void ResetRows()
        {
            lastClearCount = EventBusDebugger.ClearCount;
            lastSequence = -1;
            retainedEntries.Clear();
            visibleEntries.Clear();
            busNamesById.Clear();
            RefreshBuses();

            lastSequence = EventBusDebugger.CopyEntriesSince(lastSequence, retainedEntries);
            RebuildVisibleEntries(scrollToBottom: true);
        }

        private void AppendNewEntries()
        {
            pendingEntries.Clear();
            lastSequence = EventBusDebugger.CopyEntriesSince(lastSequence, pendingEntries);
            if (pendingEntries.Count == 0)
            {
                return;
            }

            retainedEntries.AddRange(pendingEntries);
            if (retainedEntries.Count > MaximumRowCount)
            {
                TrimOldestEntries();
                return;
            }

            foreach (EventBusDebugger.TraceEntry entry in pendingEntries)
            {
                if (Matches(entry))
                {
                    visibleEntries.Add(entry);
                }
            }
            listView.RefreshItems();
            if (isFollowing)
            {
                ScrollToBottom();
            }
            UpdateEmptyLabel();
        }

        private void TrimOldestEntries()
        {
            int removedCount = retainedEntries.Count - MaximumRowCount + TrimChunkSize;
            long firstKeptSequence = retainedEntries[removedCount].Sequence;
            retainedEntries.RemoveRange(0, removedCount);

            int removedVisibleCount = 0;
            while (removedVisibleCount < visibleEntries.Count && visibleEntries[removedVisibleCount].Sequence < firstKeptSequence)
            {
                removedVisibleCount++;
            }
            float keptOffsetPixels = scrollView.verticalScroller.value - removedVisibleCount * RowHeightPixels;

            RebuildVisibleEntries(scrollToBottom: isFollowing);
            if (!isFollowing)
            {
                SetScrollOffset(Mathf.Max(0f, keptOffsetPixels));
            }
        }

        private void RebuildVisibleEntries(bool scrollToBottom)
        {
            visibleEntries.Clear();
            foreach (EventBusDebugger.TraceEntry entry in retainedEntries)
            {
                if (Matches(entry))
                {
                    visibleEntries.Add(entry);
                }
            }
            listView.RefreshItems();
            if (scrollToBottom)
            {
                isFollowing = true;
                ScrollToBottom();
            }
            UpdateEmptyLabel();
        }

        private bool Matches(in EventBusDebugger.TraceEntry entry)
        {
            if (selectedBusName != AllBusesChoice
                && (!busNamesById.TryGetValue(entry.BusId, out string busName) || busName != selectedBusName))
            {
                return false;
            }

            return searchText.Length == 0
                || TypeNames.Get(entry.EventType).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0
                || TypeNames.Get(entry.SubjectType).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void BindRow(VisualElement element, int index)
        {
            EventBusDebugger.TraceEntry entry = visibleEntries[index];
            bool isChainStart = index > 0 && visibleEntries[index - 1].ChainId != entry.ChainId;

            string busName = null;
            if (entry.Kind == EventBusDebugger.EntryKind.Publish && selectedBusName == AllBusesChoice)
            {
                busNamesById.TryGetValue(entry.BusId, out busName);
            }
            ((TraceRow)element).Bind(entry, isChainStart, busName, timeColumnWidthPixels);
        }

        private void RefreshBuses()
        {
            EventBusDebugger.GetBuses(buses);

            bool isRenamed = false;
            foreach (EventBusDebugger.BusSnapshot bus in buses)
            {
                if (busNamesById.TryGetValue(bus.Id, out string knownName) && knownName == bus.DisplayName)
                {
                    continue;
                }
                isRenamed |= knownName != null;
                busNamesById[bus.Id] = bus.DisplayName;
            }

            if (UpdateBusMenuItems())
            {
                RebuildBusMenu();
            }
            if (isRenamed && selectedBusName != AllBusesChoice)
            {
                RebuildVisibleEntries(scrollToBottom: false);
            }
            else if (isRenamed)
            {
                listView.RefreshItems();
            }
        }

        private bool UpdateBusMenuItems()
        {
            nextBusMenuItems.Clear();
            foreach (EventBusDebugger.BusSnapshot bus in buses)
            {
                int index = IndexOfName(nextBusMenuItems, bus.DisplayName);
                if (index < 0)
                {
                    nextBusMenuItems.Add((bus.DisplayName, bus.IsDisposed));
                }
                else if (!bus.IsDisposed)
                {
                    nextBusMenuItems[index] = (bus.DisplayName, false);
                }
            }

            bool isChanged = nextBusMenuItems.Count != busMenuItems.Count;
            for (int index = 0; !isChanged && index < busMenuItems.Count; index++)
            {
                isChanged = busMenuItems[index] != nextBusMenuItems[index];
            }

            if (isChanged)
            {
                busMenuItems.Clear();
                busMenuItems.AddRange(nextBusMenuItems);
            }
            return isChanged;
        }

        private static int IndexOfName(List<(string Name, bool IsDisposed)> items, string name)
        {
            for (int index = 0; index < items.Count; index++)
            {
                if (items[index].Name == name)
                {
                    return index;
                }
            }
            return -1;
        }

        private void RebuildBusMenu()
        {
            DropdownMenu menu = busMenu.menu;
            menu.MenuItems().Clear();
            AppendBusAction(menu, AllBusesChoice, AllBusesChoice);
            if (busMenuItems.Count > 0)
            {
                menu.AppendSeparator();
            }
            foreach ((string name, bool isDisposed) in busMenuItems)
            {
                AppendBusAction(menu, isDisposed ? name + DisposedSuffix : name, name);
            }
            busMenu.text = selectedBusName;
        }

        private void AppendBusAction(DropdownMenu menu, string label, string busName)
        {
            menu.AppendAction(
                label,
                _ => SelectBus(busName),
                _ => busName == selectedBusName ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
        }

        private void SelectBus(string busName)
        {
            selectedBusName = busName;
            busMenu.text = busName;
            RebuildVisibleEntries(scrollToBottom: true);
        }

        private void UpdateEmptyLabel()
        {
            bool isEmpty = visibleEntries.Count == 0;
            emptyLabel.style.display = isEmpty ? DisplayStyle.Flex : DisplayStyle.None;
            if (isEmpty)
            {
                emptyLabel.text = retainedEntries.Count > 0 ? "No events match the current filter."
                    : isRecordingEnabled ? "No events recorded yet.\nEvents published while this window is open appear here."
                    : "Recording is paused.\nEnable Record in the toolbar to capture events.";
            }
        }

        private void OnTimeProbeGeometryChanged(GeometryChangedEvent change)
        {
            float widthPixels = 0f;
            foreach (string sample in TimeWidthSamples)
            {
                widthPixels = Mathf.Max(widthPixels, timeProbe.MeasureTextSize(sample, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x);
            }
            widthPixels = Mathf.Ceil(widthPixels);
            if (widthPixels > 0f && !Mathf.Approximately(widthPixels, timeColumnWidthPixels))
            {
                timeColumnWidthPixels = widthPixels;
                listView.RefreshItems();
            }
        }

        private void OnScrolled(float value)
        {
            if (!isScrollingProgrammatically)
            {
                isFollowing = IsScrolledToBottom();
            }
        }

        private void OnListGeometryChanged(GeometryChangedEvent change)
        {
            if (isFollowing)
            {
                ScrollToBottom();
            }
        }

        private bool IsScrolledToBottom()
        {
            Scroller scroller = scrollView.verticalScroller;
            float highValue = scroller.highValue;
            return float.IsNaN(highValue) || highValue <= 0f || scroller.value >= highValue - RowHeightPixels;
        }

        private void ScrollToBottom()
        {
            if (visibleEntries.Count == 0)
            {
                return;
            }
            isScrollingProgrammatically = true;
            try
            {
                listView.ScrollToItem(-1);
            }
            finally
            {
                isScrollingProgrammatically = false;
            }
        }

        private void SetScrollOffset(float offsetPixels)
        {
            isScrollingProgrammatically = true;
            try
            {
                scrollView.verticalScroller.value = offsetPixels;
            }
            finally
            {
                isScrollingProgrammatically = false;
            }
        }

        private static T LoadAsset<T>(string guid) where T : UnityEngine.Object
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
        }
    }
}
