Add-Type -AssemblyName System.Speech
$voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
$pcm = New-Object System.IO.MemoryStream
try {
    $voice.SelectVoiceByHints([System.Speech.Synthesis.VoiceGender]::NotSet,
        [System.Speech.Synthesis.VoiceAge]::NotSet, 0, [cultureinfo]'zh-CN')
    $format = [System.Speech.AudioFormat.SpeechAudioFormatInfo]::new(16000,
        [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,
        [System.Speech.AudioFormat.AudioChannel]::Mono)
    $voice.SetOutputToAudioStream($pcm, $format)
    $voice.Speak([string]::Concat([char[]](0x88c5,0x5907,0x591a,0x5c11,0x94b1,0xff1f)))
    $pcm.Write([byte[]]::new(160000),0,160000)
    $voice.Speak([string]::Concat([char[]](0x53ef,0x662f,0x6211,0x6ca1,0x6709,0x91d1,0x5e01,0x3002)))
    $pcm.Write([byte[]]::new(64000),0,64000)
    [Convert]::ToBase64String($pcm.ToArray())
} finally {
    $voice.Dispose()
    $pcm.Dispose()
}
