using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StorybookFarm.Client.Tests
{
    public sealed class ModalNavigationTests
    {
        private GameObject root;
        private EventSystem events;
        private Transform panel;
        private ModalNavigation navigation;

        [SetUp] public void Setup()
        {
            root = new GameObject("Navigation test");
            events = root.AddComponent<EventSystem>();
            panel = new GameObject("Modal").transform;
            panel.SetParent(root.transform);
            navigation = new ModalNavigation();
        }

        [TearDown] public void Cleanup() => Object.DestroyImmediate(root);

        private Button Button(string name, Transform parent)
        {
            var button = new GameObject(name, typeof(RectTransform)).AddComponent<Button>();
            button.transform.SetParent(parent);
            return button;
        }

        [Test] public void FocusAndNavigationStayInsideTheModalAndSkipUnavailableButtons()
        {
            var outside = Button("Background action", root.transform);
            var first = Button("First", panel);
            var disabled = Button("Disabled", panel); disabled.interactable = false;
            var hidden = Button("Hidden", panel); hidden.gameObject.SetActive(false);
            var last = Button("Last", panel);
            events.SetSelectedGameObject(outside.gameObject);
            navigation.Update(panel, events, true);
            Assert.That(events.currentSelectedGameObject, Is.EqualTo(first.gameObject));
            Assert.That(first.navigation.selectOnDown, Is.EqualTo(last));
            Assert.That(last.navigation.selectOnDown, Is.EqualTo(first));
            Assert.That(first.navigation.selectOnUp, Is.EqualTo(last));
            Assert.That(first.GetComponent<Outline>().enabled, Is.True);
            events.SetSelectedGameObject(last.gameObject);
            Assert.That(first.GetComponent<Outline>().enabled, Is.False);
            Assert.That(last.GetComponent<Outline>().enabled, Is.True);
        }

        [Test] public void RebuildPreservesSelectionAndRepairsItWhenTheSelectedActionDisappears()
        {
            var first = Button("First", panel);
            var last = Button("Last", panel);
            events.SetSelectedGameObject(last.gameObject);
            navigation.Update(panel, events, true);
            Assert.That(events.currentSelectedGameObject, Is.EqualTo(last.gameObject));
            last.interactable = false;
            navigation.Update(panel, events, true);
            Assert.That(events.currentSelectedGameObject, Is.EqualTo(first.gameObject));
            panel.gameObject.SetActive(false);
            navigation.Update(null, events, true);
            Assert.That(events.currentSelectedGameObject, Is.Null);
        }

        [Test] public void MouseOnlyOpeningDoesNotStealFocus()
        {
            Button("First", panel);
            navigation.Update(panel, events, false);
            Assert.That(events.currentSelectedGameObject, Is.Null);
        }
    }
}
