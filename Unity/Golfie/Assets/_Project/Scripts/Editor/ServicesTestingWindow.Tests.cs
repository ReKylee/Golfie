using System.Collections.Generic;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Golfie.Editor
{
    internal sealed partial class ServicesTestingWindow
    {
        private readonly List<ITestResultAdaptor> _testResults = new();
        private bool _testsRunning, _ownTestRun;
        private string _runId, _testSummary = "No local test run in this window.", _currentTest;

        private void DrawLocalTests()
        {
            Heading("Local purchase tests");
            EditorGUILayout.LabelField("Run the existing native-order lifecycle fixtures without opening a store or granting cloud value. They exercise pending, failed, deferred and confirmed callbacks, account changes and stale checkout terms.", EditorStyles.wordWrappedLabel);
            GUILayout.Space(12);
            using (new EditorGUI.DisabledScope(_testsRunning || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Run purchase tests", GUILayout.Width(150))) RunPurchaseTests();
                if (GUILayout.Button("Open Test Runner", GUILayout.Width(135))) EditorApplication.ExecuteMenuItem("Window/General/Test Runner");
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                EditorGUILayout.HelpBox("Stop Play mode before running the isolated EditMode fixtures.", MessageType.Info);
            if (_testsRunning)
            {
                EditorGUILayout.LabelField(_ownTestRun ? _currentTest ?? "Starting purchase tests..." : "Another Unity test run is active.", EditorStyles.wordWrappedLabel);
                if (_ownTestRun && _runId != null && GUILayout.Button("Cancel this run", GUILayout.Width(115))) TestRunnerApi.CancelTestRun(_runId);
            }
            GUILayout.Space(16);
            EditorGUILayout.LabelField(_testSummary, EditorStyles.boldLabel);
            foreach (var result in _testResults)
            {
                using var item = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    string icon = result.TestStatus == TestStatus.Passed ? "TestPassed" : "console.erroricon.sml";
                    GUILayout.Label(EditorGUIUtility.IconContent(icon), GUILayout.Width(18), GUILayout.Height(18));
                    EditorGUILayout.LabelField(result.Name, EditorStyles.wordWrappedLabel);
                    GUILayout.Label(result.ResultState, EditorStyles.miniLabel, GUILayout.Width(65));
                }
                if (result.TestStatus != TestStatus.Passed && !string.IsNullOrEmpty(result.Message))
                    EditorGUILayout.LabelField(result.Message, EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void RunPurchaseTests()
        {
            _testResults.Clear();
            _ownTestRun = true;
            _testsRunning = true;
            _testSummary = "Running...";
            try
            {
                _runId = _runner.Execute(new ExecutionSettings(new Filter
                {
                    testMode = TestMode.EditMode,
                    assemblyNames = new[] { "Golfie.EditMode.Tests" },
                    groupNames = new[] { @"^Golfie\.Economy\.Tests\.(PurchaseLifecycleTests|PurchaseCheckoutTests)(\.|$)" }
                }));
            }
            catch (System.Exception error) { OnError(error.Message); }
        }

        public void RunStarted(ITestAdaptor testsToRun) { _testsRunning = true; Repaint(); }
        public void TestStarted(ITestAdaptor test) { if (_ownTestRun) _currentTest = test.Name; }
        public void TestFinished(ITestResultAdaptor result)
        {
            if (!_ownTestRun || result.HasChildren) return;
            _testResults.Add(result);
            Repaint();
        }
        public void RunFinished(ITestResultAdaptor result)
        {
            _testsRunning = false;
            if (!_ownTestRun) return;
            _ownTestRun = false;
            _runId = null;
            _currentTest = null;
            _testSummary = result.PassCount + " passed / " + result.FailCount + " failed / " + result.SkipCount + " skipped";
            Message(_testSummary, result.FailCount > 0 || result.PassCount == 0 ? MessageType.Warning : MessageType.Info);
            Repaint();
        }
        public void OnError(string message)
        {
            _testsRunning = false;
            if (!_ownTestRun) return;
            _ownTestRun = false;
            _runId = null;
            _testSummary = "The test run could not complete.";
            Message(message, MessageType.Error);
            Repaint();
        }
    }
}
