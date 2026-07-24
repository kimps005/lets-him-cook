using System.Collections.Generic;
using AI.Teleop.Core;
using NUnit.Framework;

namespace AI.Teleop.Tests
{
    public sealed class TeleopDatasetIntegrityTests
    {
        [Test]
        public void SchemaV3_정상_에피소드는_무결성_검사를_통과한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.True, string.Join("\n", result.errors));
            Assert.That(result.observedStepCount, Is.EqualTo(3));
            Assert.That(result.observedActionCount, Is.EqualTo(2));
        }

        [Test]
        public void 상태에_NaN이_있으면_무결성_검사가_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[1].observation.cameraPitch = float.NaN;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("NaN 또는 Infinity"));
        }

        [Test]
        public void 원시_입력에_Infinity가_있으면_무결성_검사가_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[0].rawInput.accumulatedMouseDeltaX = float.PositiveInfinity;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("원시 입력"));
        }

        [Test]
        public void 적용_행동에_NaN이_있으면_무결성_검사가_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[0].appliedAction.yaw = float.NaN;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("적용 행동"));
        }

        [Test]
        public void 카메라_회전이_단위_사원수가_아니면_무결성_검사가_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[1].cameraPose.rotationW = 0f;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("단위 길이"));
        }

        [Test]
        public void 성공_terminal_reward가_1이_아니면_무결성_검사가_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[2].reward = TeleopDatasetSchema.STEP_REWARD;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("terminal reward"));
        }

        [Test]
        public void 실패_terminal_reward는_마이너스_1로_검증한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            manifest.success = false;
            manifest.terminationReason = TeleopDatasetSchema.TERMINATION_WRONG_SERVE;
            manifest.validForBc = false;
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[2].reward = TeleopDatasetSchema.FAILURE_REWARD;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.True, string.Join("\n", result.errors));
        }

        [Test]
        public void SchemaV2_에피소드는_무결성_검사가_거부한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            manifest.schemaVersion = 2;
            List<TeleopStepRecord> steps = CreateValidSteps();
            for (int index = 0; index < steps.Count; index++)
            {
                steps[index].schemaVersion = 2;
            }

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("지원하지 않는 schemaVersion"));
        }

        [Test]
        public void 누락_틱을_명시하지_않은_TickIndex_간격은_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[1].tickIndex = 2L;
            steps[2].tickIndex = 3L;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("누락 수"));
        }

        [Test]
        public void Manifest의_행동_순서가_바뀌면_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            manifest.actionOrder[3] = "interact_action";
            manifest.actionOrder[4] = "pitch_action";

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("actionOrder[3]"));
        }

        [Test]
        public void TerminalObservation에_행동이_붙으면_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            steps[2].hasAction = true;
            steps[2].actionFrameIndex = 2;
            manifest.actionCount = 3;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("terminal observation"));
        }

        [Test]
        public void Manifest_스텝_수가_실제_레코드와_다르면_실패한다()
        {
            TeleopEpisodeManifest manifest = CreateValidManifest();
            List<TeleopStepRecord> steps = CreateValidSteps();
            manifest.stepCount = 4;

            TeleopIntegrityResult result = TeleopDatasetValidator.ValidateEpisode(manifest, steps);

            Assert.That(result.isValid, Is.False);
            Assert.That(string.Join("\n", result.errors), Does.Contain("실제 스텝 수"));
        }

        private static TeleopEpisodeManifest CreateValidManifest()
        {
            return new TeleopEpisodeManifest
            {
                sessionId = "session_test",
                episodeId = "episode_test",
                taskType = TeleopDatasetSchema.TASK_SERVE,
                normalizedInstruction = "serve customer 3",
                instructionTemplateVersion = "serve_instruction_v1",
                startedAtUtcIso8601 = "2026-07-23T00:00:00Z",
                endedAtUtcIso8601 = "2026-07-23T00:00:00.200Z",
                elapsedSeconds = 0.2d,
                timeoutSeconds = 60f,
                success = true,
                terminationReason = TeleopDatasetSchema.TERMINATION_SUCCESS,
                validForBc = true,
                isComplete = true,
                cameraFieldOfViewDegrees = 60f,
                maxYawDeltaDegreesPerTick = 18f,
                maxPitchDeltaDegreesPerTick = 12f,
                yawPositiveDirection = "right",
                pitchPositiveDirection = "up",
                minimumCameraPitchDegrees = -80f,
                maximumCameraPitchDegrees = 80f,
                actorBindingVersion = "serve_mode_roles_v1",
                cookRigStableId = "cook_rig",
                teleopWorkerRigStableId = "teleop_worker_rig",
                cameraStableId = "teleop_camera",
                holdoutCombinationId = "serve|order=3|appearance=appearance_red|seat=seat_02",
                holdoutPolicyVersion = "serve_holdout_v1",
                splitAssignment = TeleopDatasetSchema.SPLIT_TRAIN,
                orderNumber = "3",
                customerAppearanceId = "appearance_red",
                seatId = "seat_02",
                stepCount = 3,
                actionCount = 2,
                droppedFrameCount = 0,
                droppedTickCount = 0,
                projectVersion = "test",
                buildVersion = "test",
            };
        }

        private static List<TeleopStepRecord> CreateValidSteps()
        {
            return new List<TeleopStepRecord>
            {
                CreateStep(0, 0L, 0d, hasAction: true),
                CreateStep(1, 1L, 0.1d, hasAction: true),
                CreateStep(2, 2L, 0.2d, hasAction: false),
            };
        }

        private static TeleopStepRecord CreateStep(
            int frameIndex,
            long tickIndex,
            double timestampSeconds,
            bool hasAction)
        {
            return new TeleopStepRecord
            {
                sessionId = "session_test",
                episodeId = "episode_test",
                frameIndex = frameIndex,
                tickIndex = tickIndex,
                monotonicTimestampSeconds = timestampSeconds,
                gameTimeSeconds = (float)timestampSeconds,
                unityFrameCount = frameIndex,
                tickTimestampSeconds = timestampSeconds,
                rgbRelativePath = $"frames/{frameIndex:D6}.rgb",
                rgbFrameIndex = frameIndex,
                rgbCaptureTimestampSeconds = timestampSeconds,
                rgbCaptureLatencyMilliseconds = 1f,
                observationFrameIndex = frameIndex,
                observation = new TeleopObservation
                {
                    localForwardVelocity = 0.5f,
                    localStrafeVelocity = 0f,
                    yawAngularVelocity = 10f,
                    handOccupied = 0f,
                    cameraPitch = -5f,
                },
                actionFrameIndex = hasAction ? frameIndex : -1,
                action = new TeleopAction(0.5f, 0f, 0.25f, -0.1f, 0f),
                appliedAction = new TeleopAction(0.5f, 0f, 0.25f, -0.1f, 0f),
                hasAction = hasAction,
                reward = hasAction
                    ? TeleopDatasetSchema.STEP_REWARD
                    : TeleopDatasetSchema.SUCCESS_REWARD,
                cameraPose = new TeleopCameraPose
                {
                    positionX = 1f,
                    positionY = 2f,
                    positionZ = 3f,
                    rotationW = 1f,
                },
                rawInputFrameIndex = frameIndex,
                rawInput = new TeleopRawInputSample
                {
                    wHeld = true,
                    normalizedForward = 0.5f,
                    intervalStartedAtSeconds = timestampSeconds,
                    intervalEndedAtSeconds = timestampSeconds,
                },
                isTerminalObservation = !hasAction,
                taskType = TeleopDatasetSchema.TASK_SERVE,
                normalizedInstruction = "serve customer 3",
                taskStage = "approach_customer",
                actorBindingVersion = "serve_mode_roles_v1",
                rigsAreSeparated = true,
                cameraIsBoundToTeleopWorker = true,
                recorderTargetsTeleopWorker = true,
            };
        }
    }
}
