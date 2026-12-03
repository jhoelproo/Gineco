begin;

insert into gineco_privado.estacion(huella, funcion) values
    (sha256(convert_to('sugerencias-admision-qa', 'UTF8')), 'admision'),
    (sha256(convert_to('sugerencias-consulta-qa', 'UTF8')), 'consulta');

insert into gineco_privado.alias_cuenta(exequatur, exequatur_visible, nombre)
values ('qa-directorio-01', 'QA-Directorio-01', 'Ana María Pérez'), ('qa-directorio-pendiente', null, null);
insert into gineco_privado.alias_cuenta(exequatur)
select 'qa-directorio-' || lpad(indice::text, 2, '0') from generate_series(2, 10) as indice;

insert into auth.users(id, email, raw_app_meta_data)
select gen_random_uuid(), correo, jsonb_build_object('gineco', jsonb_build_object(
    'exequatur', exequatur, 'nombre', 'Cuenta médica ' || exequatur, 'administrador', false,
    'matricula', '55555555', 'especialidad', 'Prueba'))
from gineco_privado.alias_cuenta where exequatur <> 'qa-directorio-pendiente';

do $$ begin
    if has_function_privilege('anon', 'public.gineco_sugerir_cuentas(text)', 'EXECUTE')
        or has_function_privilege('authenticated', 'public.gineco_sugerir_cuentas(text)', 'EXECUTE') then
        raise exception 'El cliente puede invocar directamente el directorio de cuentas';
    end if;
end $$;

set local role service_role;
do $$
declare clave text;
begin
    foreach clave in array array['', 'sugerencias-desconocida-qa', 'sugerencias-admision-qa'] loop
        perform set_config('request.headers', jsonb_build_object('x-gineco-estacion', clave)::text, true);
        if public.gineco_sugerir_cuentas('qa') is not null then
            raise exception 'Un puesto sin el permiso de consulta pudo consultar el directorio';
        end if;
    end loop;
end $$;

set local request.headers = '{"x-gineco-estacion":"sugerencias-consulta-qa"}';
do $$
declare
    muestra jsonb := '[{"nombre":"Ana María Pérez","usuario":"QA-Directorio-01"}]';
    prefijo text;
begin
    foreach prefijo in array array[null, '', 'A', '   a  ', repeat('a', 81), '%_', '55555555', 'qa-directorio-pendiente'] loop
        if public.gineco_sugerir_cuentas(prefijo) is distinct from '[]'::jsonb then
            raise exception 'El directorio encontró una cuenta para un filtro inválido o privado: %', prefijo;
        end if;
    end loop;

    foreach prefijo in array array['AN', 'perez', '  MARIA   PÉ ', 'qa-directorio-01'] loop
        if public.gineco_sugerir_cuentas(prefijo) is distinct from muestra then
            raise exception 'No se devolvió únicamente el nombre y usuario esperados: %', prefijo;
        end if;
    end loop;
    if jsonb_array_length(public.gineco_sugerir_cuentas('qa-directorio')) is distinct from 8 then
        raise exception 'El directorio superó el límite de resultados';
    end if;
end $$;

rollback;
