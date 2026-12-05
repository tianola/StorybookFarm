using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    public sealed class MainMenuTests
    {
        private static SaveSummary Played(int online = 0, params string[] farmers) => new SaveSummary
        {
            started = true, day = 4, season = "Spring", coins = 212, harvest = 3, plots = 8,
            farmers = farmers, online = online, archived = ""
        };

        [Test]
        public void An_empty_valley_offers_only_a_fresh_start()
        {
            var save = new SaveSummary { started = false, day = 1, season = "Spring", farmers = new string[0] };
            Assert.That(MenuText.CanContinue(save), Is.False);
            Assert.That(MenuText.PrimaryLabel(save), Is.EqualTo("Start farming"));
            Assert.That(MenuText.NewGameLabel(save, false), Is.Empty);
            Assert.That(MenuText.Summary(save), Does.StartWith("No farm yet"));
        }

        [Test]
        public void A_played_farm_offers_Continue_and_a_two_press_New_game()
        {
            var save = Played(0, "Iris");
            Assert.That(MenuText.PrimaryLabel(save), Is.EqualTo("Continue"));
            Assert.That(MenuText.NewGameLabel(save, false), Is.EqualTo("New game"));
            Assert.That(MenuText.NewGameLabel(save, true), Is.EqualTo("Press again to start over"));
            Assert.That(MenuText.Summary(save), Is.EqualTo("Day 4 of Spring · 212 coins · 8 beds · Iris"));
            Assert.That(MenuText.NewGameWarning(save), Does.Contain("day 4").And.Contain("Archive"));
        }

        [Test]
        public void The_summary_names_a_crowd_briefly_and_says_who_is_online()
        {
            Assert.That(MenuText.Summary(Played(0, "Iris", "Mira")), Does.EndWith("Iris and Mira"));
            var busy = MenuText.Summary(Played(2, "Iris", "Mira", "Tob"));
            Assert.That(busy, Does.Contain("Iris and 2 others"));
            Assert.That(busy, Does.EndWith("2 farmers are in the valley now."));
        }

        [Test]
        public void The_server_reply_parses_with_JsonUtility()
        {
            var json = "{\"started\":true,\"day\":4,\"season\":\"Spring\",\"coins\":212,\"harvest\":3,\"plots\":8," +
                       "\"farmers\":[\"Iris\"],\"online\":0,\"archived\":\"\"}";
            var save = JsonUtility.FromJson<SaveSummary>(json);
            Assert.That(save.started, Is.True);
            Assert.That(save.farmers, Is.EqualTo(new[] { "Iris" }));
            Assert.That(MenuText.Summary(null), Is.EqualTo("Looking for your farm..."));
        }
    }
}
