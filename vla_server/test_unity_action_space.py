import unittest

from unity_action_space import register_unity_action_space


class UnityActionSpaceTests(unittest.TestCase):
    def test_final_checkpoint_action_mode_is_registered_as_unity_alias(self):
        register_unity_action_space()

        from lerobot.policies.xvla.action_hub import ACTION_REGISTRY

        self.assertIn("unity_serve5_final", ACTION_REGISTRY)
        self.assertIs(
            ACTION_REGISTRY["unity_serve5_final"],
            ACTION_REGISTRY["unity_serve5"],
        )


if __name__ == "__main__":
    unittest.main()
