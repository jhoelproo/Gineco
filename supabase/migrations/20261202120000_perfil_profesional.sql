alter table gineco_privado.alias_cuenta add column matricula text, add column especialidad text;
grant update(matricula, especialidad) on gineco_privado.alias_cuenta to service_role;

create or replace function gineco_privado.datos_cuentas(alias_correo text) returns setof jsonb
language sql stable security definer set search_path = '' as $$
    select jsonb_build_object(
        'exequatur', coalesce(a.exequatur_visible, u.raw_app_meta_data #>> '{gineco,exequatur}'),
        'nombre', coalesce(a.nombre, u.raw_app_meta_data #>> '{gineco,nombre}'),
        'administrador', u.raw_app_meta_data #> '{gineco,administrador}',
        'exequaturesAnteriores', coalesce(
            (select jsonb_agg(h.exequatur order by h.exequatur)
             from gineco_privado.alias_cuenta_anterior h where h.correo = a.correo), '[]'::jsonb)
    )
    || jsonb_strip_nulls(jsonb_build_object(
        'matricula', coalesce(a.matricula, u.raw_app_meta_data #>> '{gineco,matricula}'),
        'especialidad', coalesce(a.especialidad, u.raw_app_meta_data #>> '{gineco,especialidad}')))
    from gineco_privado.alias_cuenta a
    join auth.users u on u.email = a.correo
    where (alias_correo is null or a.correo = alias_correo)
      and jsonb_typeof(u.raw_app_meta_data #> '{gineco,administrador}') = 'boolean'
      and length(u.raw_app_meta_data #>> '{gineco,exequatur}') between 1 and 40
      and length(u.raw_app_meta_data #>> '{gineco,nombre}') between 1 and 300
    order by coalesce(a.nombre, u.raw_app_meta_data #>> '{gineco,nombre}'), a.exequatur
$$;

create function public.gineco_editar_profesional(actual text, nuevo text, visible text, nuevo_nombre text, matricula text, especialidad text)
returns integer language plpgsql security invoker set search_path = '' as $$
declare estado integer;
begin
    if coalesce(length(trim(matricula)),0) not between 1 and 40 or length(especialidad) > 300 then return 400; end if;
    estado := public.gineco_editar_datos_cuenta(actual,nuevo,visible,nuevo_nombre);
    if estado = 200 then
        update gineco_privado.alias_cuenta a set matricula=trim($5), especialidad=trim($6) where a.exequatur=nuevo;
    end if;
    return estado;
end $$;
revoke all on function public.gineco_editar_profesional(text,text,text,text,text,text) from public, anon, authenticated;
grant execute on function public.gineco_editar_profesional(text,text,text,text,text,text) to service_role;
