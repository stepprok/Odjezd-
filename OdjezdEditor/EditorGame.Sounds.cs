using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;

namespace OdjezdEditor;

// Zvuky jízdy z data/train/sounds.
public partial class EditorGame
{
    private class TrainSounds : IDisposable
    {
        public readonly SoundEffect Motor, Whine, Rolling, Dynamic, HornLong, HornShort, Spring2, Spring3;
        public readonly SoundEffectInstance MotorLoop, WhineLoop, RollingLoop, DynamicLoop, HornLoop;

        public TrainSounds()
        {
            Motor = Loop("MotorStand");
            Whine = Loop("Whine");
            Rolling = Loop("RollenMittel");
            Dynamic = Loop("Dnyamic");
            HornLong = Loop("Horn_A");
            HornShort = Once("Horn_B");
            Spring2 = Once("FederSample2");
            Spring3 = Once("FederSample3");
            MotorLoop = Start(Motor);
            WhineLoop = Start(Whine);
            RollingLoop = Start(Rolling);
            DynamicLoop = Start(Dynamic);
            HornLoop = HornLong.CreateInstance();
            HornLoop.IsLooped = true;
        }

        private static string File(string name) => ProjectPaths.Resolve($"data/train/sounds/{name}.wav");

        private static SoundEffect Once(string name)
        {
            using var stream = System.IO.File.OpenRead(File(name));
            return SoundEffect.FromStream(stream);
        }

        // prolne konec se začátkem, aby smyčka nelupala
        private static SoundEffect Loop(string name)
        {
            using var reader = new BinaryReader(System.IO.File.OpenRead(File(name)));
            reader.BaseStream.Position = 12;
            int channels = 1, rate = 44100;
            while (true)
            {
                var id = new string(reader.ReadChars(4));
                int size = reader.ReadInt32();
                long next = reader.BaseStream.Position + size + (size & 1);
                if (id == "fmt ")
                {
                    reader.ReadInt16();
                    channels = reader.ReadInt16();
                    rate = reader.ReadInt32();
                }
                if (id == "data")
                {
                    var data = reader.ReadBytes(size);
                    int frame = channels * 2, fade = rate / 20, length = data.Length / frame - fade;
                    var result = data.AsSpan(0, length * frame).ToArray();
                    for (int i = 0; i < fade * channels; i++)
                    {
                        float t = (float)(i / channels) / fade;
                        float start = BitConverter.ToInt16(data, i * 2);
                        float end = BitConverter.ToInt16(data, length * frame + i * 2);
                        short mixed = (short)(start * t + end * (1 - t));
                        BitConverter.TryWriteBytes(result.AsSpan(i * 2), mixed);
                    }
                    return new SoundEffect(result, rate, (AudioChannels)channels);
                }
                reader.BaseStream.Position = next;
            }
        }

        private static SoundEffectInstance Start(SoundEffect effect)
        {
            var instance = effect.CreateInstance();
            instance.IsLooped = true;
            instance.Volume = 0;
            instance.Play();
            return instance;
        }

        public void Dispose()
        {
            foreach (var i in new[] { MotorLoop, WhineLoop, RollingLoop, DynamicLoop, HornLoop }) i.Dispose();
            foreach (var e in new[] { Motor, Whine, Rolling, Dynamic, HornLong, HornShort, Spring2, Spring3 }) e.Dispose();
        }
    }

    private TrainSounds? _sounds;
    private float _nextSpring, _lastSpeed;

    private void StartSounds()
    {
        _nextSpring = 3;
        _lastSpeed = 0;
        // bez zvukové karty nebo se špatným souborem se jede potichu
        try { _sounds = new TrainSounds(); }
        catch (Exception ex) { _message = "Zvuky se nenačetly: " + ex.Message; }
    }

    private void StopSounds()
    {
        _sounds?.Dispose();
        _sounds = null;
    }

    private void Spring(float volume) =>
        (_random.Next(2) == 0 ? _sounds!.Spring2 : _sounds!.Spring3).Play(volume, 0, 0);

    private void UpdateSounds(float dt)
    {
        if (_sounds == null) return;
        float speed = MathHelper.Clamp(_speed / 33, 0, 1);      // 1 = asi 120 km/h
        float power = MathF.Max(0, _force);
        float braking = MathF.Max(0, -_force);

        void Set(SoundEffectInstance sound, float volume, float pitch)
        {
            sound.Volume = MathHelper.Clamp(volume, 0, 1);
            sound.Pitch = MathHelper.Clamp(pitch, -1, 1);
        }

        Set(_sounds.MotorLoop, 0.25f + power * 0.3f, power * 0.3f + speed * 0.2f);
        Set(_sounds.WhineLoop, MathF.Min(1, _speed / 3) * (0.05f + power * 0.3f), -0.5f + speed * 1.2f);
        Set(_sounds.RollingLoop, MathF.Sqrt(speed) * 0.7f, -0.25f + speed * 0.45f);
        Set(_sounds.DynamicLoop, braking * MathHelper.Clamp((_speed - 2) / 8, 0, 1) * 0.6f, -0.3f + speed * 0.6f);

        // pérování: občas za jízdy a cuknutí při zastavení
        if (_speed > 3 && (_nextSpring -= dt) <= 0)
        {
            Spring(0.15f + speed * 0.2f);
            _nextSpring = Between(3, 9);
        }
        if (_lastSpeed > 0.05f && _speed <= 0.05f) Spring(0.35f);
        _lastSpeed = _speed;

        // H drž pro dlouhou houkačku, J krátké zahoukání
        bool horn = Keyboard.GetState().IsKeyDown(Keys.H);
        if (horn && _sounds.HornLoop.State != SoundState.Playing) _sounds.HornLoop.Play();
        if (!horn && _sounds.HornLoop.State == SoundState.Playing) _sounds.HornLoop.Stop();
        if (WasPressed(Keys.J)) _sounds.HornShort.Play(0.8f, 0, 0);
    }
}
