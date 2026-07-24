using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AI.Teleop.Tests
{
    public sealed class TeleopEpisodeWriterTests
    {
        private string _datasetRoot;
        private GameObject _writerHost;

        [TearDown]
        public void TearDown()
        {
            if (_writerHost != null)
            {
                UnityEngine.Object.DestroyImmediate(_writerHost);
            }

            if (!string.IsNullOrWhiteSpace(_datasetRoot) &&
                Directory.Exists(_datasetRoot))
            {
                Directory.Delete(_datasetRoot, true);
            }
        }

        [Test]
        public void 작성_중인_에피소드를_폐기하면_부분_폴더와_완료_폴더가_남지_않는다()
        {
            _datasetRoot = Path.Combine(
                Path.GetTempPath(),
                "teleop-writer-discard-" + Guid.NewGuid().ToString("N"));
            _writerHost = new GameObject("TeleopEpisodeWriterTests");

            Type writerType = Type.GetType(
                "AI.Teleop.TeleopEpisodeWriter, Assembly-CSharp",
                true);
            Component writer = _writerHost.AddComponent(writerType);

            MethodInfo beginEpisode = writerType.GetMethod("BeginEpisode");
            object[] beginArguments =
            {
                _datasetRoot,
                "session",
                "episode",
                2,
                null,
            };
            bool began = (bool)beginEpisode.Invoke(writer, beginArguments);
            Assert.That(began, Is.True, beginArguments[4] as string);

            string finalDirectory =
                Path.Combine(_datasetRoot, "session", "episode");
            string partialDirectory = finalDirectory + ".partial";
            Assert.That(Directory.Exists(partialDirectory), Is.True);

            MethodInfo discardEpisode = writerType.GetMethod("DiscardEpisode");
            object[] discardArguments = { 5000, null };
            bool discarded =
                (bool)discardEpisode.Invoke(writer, discardArguments);

            Assert.That(discarded, Is.True, discardArguments[1] as string);
            Assert.That(Directory.Exists(partialDirectory), Is.False);
            Assert.That(Directory.Exists(finalDirectory), Is.False);

            PropertyInfo isWriting = writerType.GetProperty("IsWriting");
            Assert.That((bool)isWriting.GetValue(writer), Is.False);
        }
    }
}
