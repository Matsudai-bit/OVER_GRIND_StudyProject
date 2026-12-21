using System;
using System.Collections.Generic;

/// <summary>フェーズで使用する型別パラメータを保持します。従来のS1 APIも維持します。</summary>
public sealed class BossPhaseParameters
{
    // パラメータを持たないフェーズの読み取り専用データ
    private static readonly BossPhaseParameters EMPTY = new BossPhaseParameters();

    // データ型ごとの参照（生成時のみ登録）
    private readonly Dictionary<Type, object> m_values = new();

    /// <summary>空のフェーズパラメータを取得します。</summary>
    public static BossPhaseParameters Empty => EMPTY;

    /// <summary>既存ボス1の突進パラメータです。新規コードはTryGetを使用します。</summary>
    public S1BossChargeAttackParameters ChargeAttack =>
        TryGet<S1BossChargeAttackParameters>(out var value) ? value : default;

    /// <summary>既存ボス1の連続突進パラメータです。</summary>
    public S1P3BossSequentialChargeAttackParameters SequentialChargeAttack =>
        TryGet<S1P3BossSequentialChargeAttackParameters>(out var value) ? value : default;

    /// <summary>空のパラメータ集合を生成します。</summary>
    public BossPhaseParameters() { }

    /// <summary>従来の突進パラメータ生成APIです。</summary>
    /// <param name="chargeAttackParameters">突進パラメータ。</param>
    public BossPhaseParameters(S1BossChargeAttackParameters chargeAttackParameters) =>
        Register(chargeAttackParameters);

    /// <summary>従来の連続突進パラメータ生成APIです。</summary>
    /// <param name="sequentialChargeAttackParameters">連続突進パラメータ。</param>
    public BossPhaseParameters(S1P3BossSequentialChargeAttackParameters sequentialChargeAttackParameters) =>
        Register(sequentialChargeAttackParameters);

    /// <summary>ステージに依存せず、任意の型のパラメータ集合を生成します。</summary>
    /// <param name="values">型の異なるパラメータ。nullは登録しません。</param>
    /// <returns>生成したパラメータ集合。</returns>
    public static BossPhaseParameters Create(params object[] values)
    {
        var result = new BossPhaseParameters();

        // 必要な参照と処理条件を確認します。
        if (values != null)
            foreach (object value in values)
                if (value != null) result.m_values[value.GetType()] = value;
        return result;
    }

    /// <summary>指定した型のパラメータを取得します。</summary>
    /// <typeparam name="T">パラメータ型。</typeparam>
    /// <param name="value">取得した値。</param>
    /// <returns>true：登録済み。false：未登録。</returns>
    public bool TryGet<T>(out T value)
    {
        // 必要な参照と処理条件を確認します。
        if (m_values.TryGetValue(typeof(T), out var stored) && stored is T typed)
        {
            value = typed;
            return true;
        }
        value = default;
        return false;
    }

    /// <summary>既存コンストラクタ用に宣言型で登録します。</summary>
    /// <param name="value">型をキーとして登録する設定値。</param>
    private void Register<T>(T value)
    {
        if (value is not null) m_values[typeof(T)] = value;
    }
}
